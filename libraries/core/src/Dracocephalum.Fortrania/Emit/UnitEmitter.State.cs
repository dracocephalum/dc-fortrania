using System.Globalization;
using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Emit;

/// <content>
/// Writes what a program unit keeps between calls. Kept are the variables
/// the unit declares <c>SAVE</c> or initializes with <c>DATA</c>, and
/// nothing else: what a unit does not keep is taken for a call, however
/// large it is. They lie in one block of the instance's memory per
/// unit, handed out on the first call and given the <c>DATA</c> values
/// then. Inside the method each is a pointer into the block, and from there
/// on is written exactly as a dummy argument is.
/// </content>
internal sealed partial class UnitEmitter
{
    // Where each kept variable lies in the unit's block, by its name.
    private readonly Dictionary<string, int> _offsets = new(StringComparer.Ordinal);
    private int _stateSize;

    private bool IsKept(Symbol symbol) => _offsets.ContainsKey(symbol.Name);

    private string StateField => "_state_" + MemberStem;

    private string StateLoader => "_load_" + MemberStem;

    // The unit's name as what the class holds of it is named from it: with
    // the word of its variant after it, for a unit written for several
    // platforms, whose variants are all parts of one class.
    private string MemberStem => _variant is null ? UnitName : $"{UnitName}_{_variant.Key}";

    private string UnitName => _table.Unit.Header?.Statement switch
    {
        null => CSharpEmitter.MainProgramName,
        Statement.Program program => program.Name,
        Statement.BlockData blockData => blockData.Name ?? CSharpEmitter.BlockDataName,
        var heading => heading.ProcedureHeading().Name,
    };

    // Places the kept variables one after another, each at a multiple of
    // the size of its elements.
    private void LayOutState()
    {
        var initialized = new HashSet<string>(StringComparer.Ordinal);
        Roots(_table.Data.SelectMany(group => group.Targets), initialized);
        LayOutOverlays();
        LayOutCommons();

        // A common block is given its values by a block data subprogram,
        // which nothing calls, and by no other unit; and such a unit gives
        // values to nothing else, having no statement that could use them.
        var isBlockData = _table.Unit.Header?.Statement is Statement.BlockData;
        if (_table.Symbols.FirstOrDefault(symbol => initialized.Contains(symbol.Name) && IsInCommon(symbol) != isBlockData) is { } given)
        {
            _line = given.Line;
            throw isBlockData
                ? new SourceLocation(given.Line, given.IncludeFile).Error($"{given.Name} is given a value in a block data subprogram, and is in no common block.")
                : Unsupported("a DATA statement for a variable of a common block, outside a block data subprogram");
        }

        bool IsKeptAlone(Symbol symbol) => symbol.IsSaved || _table.SavesEverything || initialized.Contains(symbol.Name);

        // Variables that share storage are kept together or not at all,
        // and take their places in the block as one. Those laid over a
        // variable of a common block have their places there.
        foreach (var overlay in _overlays.Where(overlay => !overlay.IsInCommon))
        {
            overlay.IsKept = overlay.Starts.Keys.Any(IsKeptAlone);
            if (!overlay.IsKept)
            {
                continue;
            }

            Reserve(overlay.Size, 8);
            foreach (var (member, start) in overlay.Starts)
            {
                _offsets[member.Name] = (int)(_stateSize + start);
            }

            _stateSize += (int)overlay.Size;
        }

        foreach (var symbol in _table.Symbols.Where(symbol => symbol is { Kind: SymbolKind.Variable, IsDummyArgument: false, IsEntryPoint: false }))
        {
            if (_overlayOf.ContainsKey(symbol.Name) || IsInCommon(symbol))
            {
                continue;
            }

            if (!IsKeptAlone(symbol))
            {
                continue;
            }

            _line = symbol.Line;
            var bytes = ElementCount(symbol) * ElementSize(symbol);
            Reserve(bytes, Math.Min(ElementSize(symbol), 8));
            _offsets[symbol.Name] = _stateSize;
            _stateSize += (int)bytes;
        }

        _stateSize = (_stateSize + 7) / 8 * 8;
    }

    // Moves the end of the block up to a multiple of an alignment, having
    // made sure that so many bytes more still fit.
    private void Reserve(long bytes, long alignment)
    {
        if (_stateSize + bytes > int.MaxValue - 16)
        {
            throw Unsupported("kept variables of two gigabytes or more in one program unit");
        }

        _stateSize = (int)((_stateSize + alignment - 1) / alignment * alignment);
    }

    private static void Roots(IEnumerable<DataTarget> targets, HashSet<string> names)
    {
        foreach (var target in targets)
        {
            switch (target)
            {
                case DataTarget.Variable variable:
                    names.Add(Root(variable.Designator));
                    break;
                case DataTarget.ImpliedDo loop:
                    Roots(loop.Targets, names);
                    break;
            }
        }
    }

    private long ElementCount(Symbol symbol)
    {
        long count = 1;
        foreach (var bound in symbol.Dimensions)
        {
            count *= ConstantExtent(bound) ?? throw Unsupported("an array whose size is not constant that is kept between calls, given a value by DATA, in a common block or sharing storage");
        }

        return count;
    }

    // The bytes one element takes: for character data its length.
    private long ElementSize(Symbol symbol) => symbol.Type!.Type == DataType.Character
        ? GetConstantLength(symbol)
        : symbol.Type.Type.GetStorageSize();

    private TreeStatement.Declare KeptDeclaration(Symbol symbol) => PlacedDeclaration(symbol, "_state", _offsets[symbol.Name]);

    // Declares a variable as a pointer to its place in a block of bytes.
    private static TreeStatement.Declare PlacedDeclaration(Symbol symbol, string block, long place)
    {
        var type = symbol.Type!.Type.ToCSharpStorageType();
        var name = symbol.Name.ToCSharpLocal();
        var address = Add(Plus(new TreeExpression.Local(block)), Plus(new TreeExpression.Integer(place)));
        return new TreeStatement.Declare(
            type + "*",
            name,
            type == "byte" ? address : new TreeExpression.Converted(type + "*", new TreeExpression.Grouped(address)));
    }

    // The field that holds the unit's block, and the method that hands the
    // block out on the first call and stores the DATA values in it. The
    // method is kept out of line, so that every later call pays for a load
    // and a test and nothing more.
    private TreeMember[] StateMembers()
    {
        if (_stateSize == 0)
        {
            return [];
        }

        var state = new TreeExpression.Local("_state");
        var data = new List<TreeStatement>();
        var named = new List<Symbol>();
        WriteData(data, named);

        List<TreeStatement> body =
        [
            new TreeStatement.Declare("byte*", state.Name, new TreeExpression.Call("_stateMemory.Allocate", [new TreeExpression.Integer(_stateSize)])),
            .. named.Select(KeptDeclaration),
            .. data,
            new TreeStatement.Assign(new TreeExpression.Local(StateField), state),
            new TreeStatement.Return(state),
        ];

        return
        [
            new TreeField("byte*", StateField),
            new TreeMethod([], "byte*", StateLoader, [], [], [], body) { IsPublic = false, IsKeptOutOfLine = true },
        ];
    }

    // The lines that open a method that names kept variables. A method that
    // names none does not ask for the block.
    private void WriteStateAccess(List<TreeStatement> file)
    {
        var kept = _table.Symbols.Where(symbol => IsKept(symbol) && _named.Contains(symbol)).ToList();
        if (kept.Count == 0)
        {
            return;
        }

        var state = new TreeExpression.Local("_state");
        file.Add(new TreeStatement.Declare("byte*", state.Name, new TreeExpression.Local(StateField)));
        file.Add(new TreeStatement.If(
        [
            new TreeStatement.Branch(
                new TreeExpression.Binary(TreeExpression.Operation.Equal, state, new TreeExpression.Null()),
                [new TreeStatement.Assign(state, new TreeExpression.Call(StateLoader, []))]),
        ]));

        file.AddRange(kept.Select(KeptDeclaration));
    }

    // The character elements a DATA statement gives a part of, each of
    // which is blanks first.
    private readonly HashSet<(Symbol Variable, long Element)> _blanked = [];

    // One element, or part of one, that a DATA statement gives a value.
    private readonly record struct Initialized(Symbol Variable, long Element, int? First, int? Length, Constant Value);

    // The statements that store the DATA values, and the variables they
    // name: of every variable, or of those wanted alone.
    private void WriteData(List<TreeStatement> data, List<Symbol> named, Func<Symbol, bool>? isWanted = null)
    {
        _line = (_table.Unit.Header ?? _table.Unit.End).Source.Line;
        _blanked.Clear();

        foreach (var group in _table.Data)
        {
            var places = new List<(Symbol Variable, long Element, int? First, int? Length)>();
            Expand(group.Targets, [], places);

            var values = new List<Constant>(places.Count);
            foreach (var value in group.Values)
            {
                var times = value.Repeat is null ? 1 : Whole(value.Repeat, []);
                var constant = _evaluator.TryEvaluate(value.Value, _line)
                    ?? throw Unsupported("a DATA value that is not a constant");
                values.AddRange(Enumerable.Repeat(constant, times));
            }

            if (values.Count != places.Count)
            {
                throw Unsupported("a DATA statement with a different number of values than of variables");
            }

            var items = places
                .Select((place, index) => new Initialized(place.Variable, place.Element, place.First, place.Length, values[index]))
                .Where(item => isWanted is null || isWanted(item.Variable))
                .ToList();

            // Elements that follow one another and take the same value are
            // written together.
            for (var start = 0; start < items.Count;)
            {
                var end = start + 1;
                while (end < items.Count && Follows(items[end - 1], items[end]))
                {
                    end++;
                }

                WriteRun(data, items[start], end - start, named);
                start = end;
            }
        }
    }

    private static bool Follows(Initialized last, Initialized next) =>
        next.Variable == last.Variable
        && next.Element == last.Element + 1
        && last.First is null
        && next.First is null
        && next.Value == last.Value;

    private void WriteRun(List<TreeStatement> data, Initialized first, int count, List<Symbol> named)
    {
        var type = first.Variable.Type!.Type;
        var name = new TreeExpression.Local(first.Variable.Name.ToCSharpLocal());

        // The block is zero when handed out, so a zero need not be stored.
        if (first.Value is Constant.Integer { Value: 0 } or Constant.Real { Value: 0f } or Constant.DoublePrecision { Value: 0.0 } or Constant.Logical { Value: false }
            && type != DataType.Character
            && !IsNegativeZero(first.Value))
        {
            return;
        }

        if (!named.Contains(first.Variable))
        {
            named.Add(first.Variable);
        }

        if (type == DataType.Character)
        {
            if (first.Value is not Constant.Character)
            {
                throw Unsupported("a DATA value of another type than its variable");
            }

            var value = Text(((Constant.Character)first.Value).Value);
            var size = ElementSize(first.Variable);
            var length = new TreeExpression.Integer(size);

            TreeStatement Stores(TreeExpression address, TreeExpression held) =>
                Assigned(new Code(address, DataType.Character, held), value);

            if (first.First is { } position)
            {
                // The rest of a variable given a part is blanks under the
                // reference compiler, where one given nothing is zeros.
                if (_blanked.Add((first.Variable, first.Element)))
                {
                    TreeExpression element = first.Element == 0 ? name : Add(Plus(name), Plus(new TreeExpression.Integer(first.Element * size)));
                    var blank = new TreeExpression.Converted("byte", new TreeExpression.Character(' '));
                    data.Add(new TreeStatement.Evaluate(new TreeExpression.MemberCall(new TreeExpression.New("Span<byte>", [element, length]), "Fill", [blank])));
                }

                var address = Add(Plus(name), Plus(new TreeExpression.Integer((first.Element * size) + position - 1)));
                data.Add(Stores(address, new TreeExpression.Integer(first.Length!.Value)));
            }
            else if (count == 1)
            {
                data.Add(Stores(first.Element == 0 ? name : Add(Plus(name), Plus(new TreeExpression.Integer(first.Element * size))), length));
            }
            else
            {
                // A run of elements that take one value: a loop over them.
                var k = new TreeExpression.Local("_k");
                var address = Add(Plus(name), Plus(new TreeExpression.Product([k, length])));
                data.Add(new TreeStatement.For(
                    new TreeStatement.Declare("var", k.Name, new TreeExpression.Integer(first.Element)),
                    new TreeExpression.Binary(TreeExpression.Operation.Less, k, new TreeExpression.Integer(first.Element + count)),
                    [new TreeStatement.Increment(k)],
                    [Stores(address, length)]));
            }

            return;
        }

        TreeExpression stored = first.Value is Constant.Character { IsHollerith: true } hollerith
            ? HollerithNode(hollerith.Value, type, first.Variable.Name)
            : new TreeExpression.Number(Initial(first.Value, type));
        if (count < 4)
        {
            for (var index = 0; index < count; index++)
            {
                data.Add(new TreeStatement.Assign(new TreeExpression.Indexed(name, new TreeExpression.Integer(first.Element + index)), stored));
            }
        }
        else
        {
            // Longer runs are one fill.
            TreeExpression address = first.Element == 0 ? name : Add(Plus(name), Plus(new TreeExpression.Integer(first.Element)));
            var run = new TreeExpression.New($"Span<{type.ToCSharpStorageType()}>", [address, new TreeExpression.Integer(count)]);
            data.Add(new TreeStatement.Evaluate(new TreeExpression.MemberCall(run, "Fill", [stored])));
        }
    }

    // A Hollerith constant given to a number: the runtime reads the
    // number from the characters, which are the same on every machine
    // where the number is not. Where the characters written are not the
    // ones the number takes, fewer with blanks after them or more than
    // fit, the constant as written is noted beside them; and where some
    // are dropped it is said, which no compiler does.
    private TreeExpression.Call HollerithNode(string characters, DataType type, string taker)
    {
        var fitted = HollerithValue.FitTo(characters, type);
        if (fitted.Any(character => character > '\u007f'))
        {
            throw Unsupported("a Hollerith constant with a character outside ASCII");
        }

        if (characters.Length > fitted.Length)
        {
            _warnings.Add(new EmittedWarning(
                _line,
                $"The Hollerith constant {characters.Length}H{characters} has {characters.Length} characters, and {taker}, which takes it, has room for {fitted.Length}: the rest are dropped."));
        }

        TreeExpression text = new TreeExpression.Utf8(fitted);
        return new TreeExpression.Call(
            Runtime($"Hollerith<{type.ToCSharpStorageType()}>"),
            [fitted == characters ? text : new TreeExpression.Noted(text, $"{characters.Length}H{characters}")]);
    }

    private static bool IsNegativeZero(Constant value) => value switch
    {
        Constant.Real real => float.IsNegative(real.Value),
        Constant.DoublePrecision number => double.IsNegative(number.Value),
        _ => false,
    };

    // A DATA value as it is stored in a variable of the given type, with
    // the conversion an assignment would make.
    private Constant Initial(Constant value, DataType type)
    {
        return (type, value) switch
        {
            (DataType.Logical, Constant.Logical logical) => new Constant.Integer(logical.Value ? 1 : 0),
            (DataType.Integer, Constant.Integer) => value,
            (DataType.Integer, Constant.Real real) => new Constant.Integer((int)real.Value),
            (DataType.Integer, Constant.DoublePrecision number) => new Constant.Integer((int)number.Value),
            (DataType.Real, Constant.Integer integer) => new Constant.Real(integer.Value),
            (DataType.Real, Constant.Real) => value,
            (DataType.Real, Constant.DoublePrecision number) => new Constant.Real((float)number.Value),
            (DataType.DoublePrecision, Constant.Integer integer) => new Constant.DoublePrecision(integer.Value),
            (DataType.DoublePrecision, Constant.Real real) => new Constant.DoublePrecision(real.Value),
            (DataType.DoublePrecision, Constant.DoublePrecision) => value,
            (DataType.Complex, Constant.Complex) => value,
            (DataType.Complex, Constant.DoubleComplex complex) => new Constant.Complex((float)complex.RealPart, (float)complex.ImaginaryPart),
            (DataType.Complex, Constant.Integer integer) => new Constant.Complex(integer.Value, 0f),
            (DataType.Complex, Constant.Real real) => new Constant.Complex(real.Value, 0f),
            (DataType.Complex, Constant.DoublePrecision number) => new Constant.Complex((float)number.Value, 0f),
            (DataType.DoubleComplex, Constant.DoubleComplex) => value,
            (DataType.DoubleComplex, Constant.Complex complex) => new Constant.DoubleComplex(complex.RealPart, complex.ImaginaryPart),
            (DataType.DoubleComplex, Constant.Integer integer) => new Constant.DoubleComplex(integer.Value, 0.0),
            (DataType.DoubleComplex, Constant.Real real) => new Constant.DoubleComplex(real.Value, 0.0),
            (DataType.DoubleComplex, Constant.DoublePrecision number) => new Constant.DoubleComplex(number.Value, 0.0),
            _ => throw Unsupported("a DATA value of another type than its variable"),
        };
    }

    // Lists the elements a DATA statement names, in the order its values
    // are given: a whole array is all its elements, and an implied loop is
    // run here, with its variable taking each value in turn.
    private void Expand(
        IReadOnlyList<DataTarget> targets,
        Dictionary<string, int> loopVariables,
        List<(Symbol Variable, long Element, int? First, int? Length)> places)
    {
        foreach (var target in targets)
        {
            switch (target)
            {
                case DataTarget.ImpliedDo loop:
                    var first = Whole(loop.First, loopVariables);
                    var last = Whole(loop.Last, loopVariables);
                    var step = loop.Step is null ? 1 : Whole(loop.Step, loopVariables);
                    if (step == 0)
                    {
                        throw Unsupported("a DATA implied loop with a step of zero");
                    }

                    for (var value = first; step > 0 ? value <= last : value >= last; value += step)
                    {
                        loopVariables[loop.ControlVariable] = value;
                        Expand(loop.Targets, loopVariables, places);
                    }

                    loopVariables.Remove(loop.ControlVariable);
                    break;

                case DataTarget.Variable { Designator: Expression.Substring substring }:
                    var (variable, element) = Place(substring.Target, loopVariables);
                    var from = substring.First is null ? 1 : Whole(substring.First, loopVariables);
                    var to = substring.Last is null ? (int)ElementSize(variable) : Whole(substring.Last, loopVariables);
                    places.Add((variable, element, from, to - from + 1));
                    break;

                case DataTarget.Variable { Designator: Expression.Name name } when _table.Find(name.Identifier) is { IsArray: true } array:
                    for (long index = 0, count = ElementCount(array); index < count; index++)
                    {
                        places.Add((array, index, null, null));
                    }

                    break;

                case DataTarget.Variable variableTarget:
                    var place = Place(variableTarget.Designator, loopVariables);
                    places.Add((place.Variable, place.Element, null, null));
                    break;
            }
        }
    }

    // A variable, or the element of an array its subscripts select.
    private (Symbol Variable, long Element) Place(Expression designator, Dictionary<string, int> loopVariables)
    {
        if (designator is Expression.Name name)
        {
            return (_table.Find(name.Identifier)!, 0);
        }

        var reference = (Expression.Reference)designator;
        var array = _table.Find(reference.Identifier)!;
        long element = 0;
        long stride = 1;
        for (var dimension = 0; dimension < reference.Arguments.Count; dimension++)
        {
            var bound = array.Dimensions[dimension];
            var lower = ConstantBound(bound.Lower, 1) ?? throw Unsupported("an array whose size is not constant given a value by DATA");
            element += (Whole(reference.Arguments[dimension], loopVariables) - lower) * stride;
            stride *= ConstantExtent(bound) ?? 1;
        }

        return (array, element);
    }

    // The value of an integer expression made of constants and the
    // variables of the implied loops around it.
    private int Whole(Expression expression, Dictionary<string, int> loopVariables)
    {
        switch (expression)
        {
            case Expression.Name name when loopVariables.TryGetValue(name.Identifier, out var value):
                return value;
            case Expression.Parenthesized parenthesized:
                return Whole(parenthesized.Inner, loopVariables);
            case Expression.Unary { Operator: UnaryOperator.Minus } negated:
                return -Whole(negated.Operand, loopVariables);
            case Expression.Unary { Operator: UnaryOperator.Plus } same:
                return Whole(same.Operand, loopVariables);
            case Expression.Binary { Operator: BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply or BinaryOperator.Divide } binary:
                var left = Whole(binary.Left, loopVariables);
                var right = Whole(binary.Right, loopVariables);
                return binary.Operator switch
                {
                    BinaryOperator.Add => left + right,
                    BinaryOperator.Subtract => left - right,
                    BinaryOperator.Multiply => left * right,
                    _ => left / right,
                };
            default:
                return Known(expression) ?? throw Unsupported("a DATA subscript or count that is not plain integer arithmetic");
        }
    }
}
