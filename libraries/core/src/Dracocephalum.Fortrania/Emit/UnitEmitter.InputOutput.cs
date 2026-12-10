using System.Globalization;
using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Emit;

/// <content>
/// Turns input and output statements into the program tree. Each becomes
/// calls on the instance's <c>_io</c>, which alone knows what is behind a
/// unit. A statement that connects, inquires or positions is one call that
/// gives its status. A statement that transfers is a call that begins it,
/// one for each item of its list, and one that ends it and gives the
/// status. The status goes where <c>IOSTAT</c> says; where the statement
/// has none, a failure ends the program, which here is an exception.
/// A statement that names a unit or a file says first which program unit
/// it is in; one on a character variable reaches no file and does not.
/// </content>
internal sealed partial class UnitEmitter
{
    private const string IO = "_io";

    /// <summary>The class, nested in a library's, that holds the classes of its program units; the runtime looks for it by this name.</summary>
    internal const string ProgramUnitsClass = "ProgramUnits";

    /// <summary>The field of a program unit's class that holds its one instance; the runtime looks for it by this name.</summary>
    internal const string ProgramUnitInstance = "Value";

    private static TreeExpression.Call OnIO(string method, params IEnumerable<TreeExpression> arguments) => new($"{IO}.{method}", [.. arguments]);

    // A call for a statement that names a unit or a file: what the unit is
    // goes first, so that whoever the statement reaches can tell where it
    // came from.
    private TreeExpression.Call OnIOFromHere(string method, params IEnumerable<TreeExpression> arguments) =>
        OnIO(method, [new TreeExpression.Local($"{ProgramUnitsClass}.{_options.Convention.ProcedureName(UnitName)}.{ProgramUnitInstance}"), .. arguments]);

    // The class of the unit: named as the method the unit's own heading
    // became, and holding the one instance of itself, which is made when a
    // statement first passes it. A unit written for several platforms has
    // one, written with the methods that choose between its variants, and
    // none in a variant's own file.
    private IEnumerable<TreeMember> ProgramUnitMembers() =>
        _variant is null ? [CreateProgramUnitClass(UnitName, _options.Convention)] : [];

    /// <summary>Gives the class of a program unit, as a member of the file it is written in.</summary>
    /// <param name="unit">The unit's FORTRAN name.</param>
    /// <param name="convention">What the unit's method is named, which the class is named as.</param>
    internal static TreeSingletonClass CreateProgramUnitClass(string unit, EmitConvention convention) =>
        new(ProgramUnitsClass, convention.ProcedureName(unit), "FortranProgramUnit", ProgramUnitInstance, $"The program unit {unit}.");

    private void WriteInputOutput(Statement statement)
    {
        switch (statement)
        {
            case Statement.Open open:
                WriteOpen(Controls("OPEN", open.Controls, "UNIT", "FILE", "STATUS", "ACCESS", "FORM", "RECL", "BLANK", "CONVERT", "IOSTAT", "ERR"));
                break;

            case Statement.Close close:
                var closing = Controls("CLOSE", close.Controls, "UNIT", "STATUS", "IOSTAT", "ERR");
                Finish(OnIOFromHere("Close", [Unit(closing), .. Specifier(closing, "STATUS", "status")]), closing);
                break;

            case Statement.Inquire inquire:
                WriteInquire(Controls(
                    "INQUIRE",
                    inquire.Controls,
                    ["UNIT", "FILE", "EXIST", "OPENED", "NUMBER", "NAME", "NAMED", "RECL", "NEXTREC", "IOSTAT", "ERR", .. InquiredText.Select(answer => answer.Keyword)]));
                break;

            case Statement.Rewind rewind:
                var rewinding = Controls("REWIND", rewind.Controls, "UNIT", "IOSTAT", "ERR");
                Finish(OnIOFromHere("Rewind", Unit(rewinding)), rewinding);
                break;

            case Statement.Read read:
                WriteTransfer("READ", read.Controls, read.Items, isRead: true);
                break;

            case Statement.Write write:
                WriteTransfer("WRITE", write.Controls, write.Items, isRead: false);
                break;

            // PRINT writes where WRITE with an asterisk for its unit does.
            case Statement.Print print:
                WriteText([new TreeExpression.Integer(6)], ResolveFormat(print.Format), null, print.Items, isRead: false, []);
                break;

            case Statement.Backspace backspace:
                var backing = Controls("BACKSPACE", backspace.Controls, "UNIT", "IOSTAT", "ERR");
                Finish(OnIOFromHere("Backspace", Unit(backing)), backing);
                break;

            case Statement.EndFile endFile:
                var ending = Controls("ENDFILE", endFile.Controls, "UNIT", "IOSTAT", "ERR");
                Finish(OnIOFromHere("EndFile", Unit(ending)), ending);
                break;

            default:
                throw Unsupported("this input or output statement");
        }
    }

    // The control list by keyword. The first item may leave its keyword
    // out and is then the unit, and the second the format.
    private Dictionary<string, Expression?> Controls(string statement, IReadOnlyList<IOControl> controls, params string[] known)
    {
        var byKeyword = new Dictionary<string, Expression?>(StringComparer.Ordinal);
        for (var index = 0; index < controls.Count; index++)
        {
            var keyword = controls[index].Keyword ?? (index == 0 ? "UNIT" : "FMT");
            if (!known.Contains(keyword, StringComparer.Ordinal))
            {
                throw Unsupported($"{statement} with {keyword}");
            }

            byKeyword[keyword] = controls[index].Value;
        }

        return byKeyword;
    }

    private TreeExpression Unit(Dictionary<string, Expression?> controls) =>
        controls.GetValueOrDefault("UNIT") is { } unit && Value(unit) is { Type: DataType.Integer } number
            ? number.Node
            : throw Unsupported("input or output that names no unit by its number");

    private void WriteOpen(Dictionary<string, Expression?> controls)
    {
        var arguments = new List<TreeExpression> { Unit(controls) };
        arguments.AddRange(Specifier(controls, "FILE", "file"));
        arguments.AddRange(Specifier(controls, "STATUS", "status"));
        arguments.AddRange(Specifier(controls, "ACCESS", "access"));
        arguments.AddRange(Specifier(controls, "FORM", "form"));
        arguments.AddRange(Specifier(controls, "BLANK", "blank"));

        if (controls.GetValueOrDefault("RECL") is { } length)
        {
            arguments.Add(new TreeExpression.NamedArgument("recl", StoredNode(Value(length), DataType.Integer)));
        }

        // The byte order of an unformatted file: outside FORTRAN 77, and
        // taken because the reference compiler and another in wide use
        // give it one meaning.
        arguments.AddRange(Specifier(controls, "CONVERT", "convert"));
        Finish(OnIOFromHere("Open", arguments), controls);
    }

    // What INQUIRE answers in words, by keyword, with the runtime's name
    // for the place the answer goes.
    private static readonly (string Keyword, string Parameter)[] InquiredText =
    [
        ("ACCESS", "access"), ("SEQUENTIAL", "sequential"), ("DIRECT", "direct"), ("FORM", "form"),
        ("FORMATTED", "formatted"), ("UNFORMATTED", "unformatted"), ("BLANK", "blank"),
    ];

    private void WriteInquire(Dictionary<string, Expression?> controls)
    {
        var byFile = controls.GetValueOrDefault("FILE") is not null;
        if (byFile == controls.ContainsKey("UNIT"))
        {
            throw Unsupported("INQUIRE that names both a file and a unit, or neither");
        }

        var arguments = new List<TreeExpression> { byFile ? Bytes(controls["FILE"]!) : Unit(controls) };

        foreach (var (keyword, parameter) in new[] { ("EXIST", "exist"), ("OPENED", "opened"), ("NUMBER", "number"), ("NAMED", "named"), ("RECL", "recl"), ("NEXTREC", "nextRecord") })
        {
            if (controls.GetValueOrDefault(keyword) is { } answer)
            {
                arguments.Add(new TreeExpression.NamedArgument(parameter, ArgumentNode(answer, null).Address));
            }
        }

        foreach (var (keyword, parameter) in InquiredText.Prepend(("NAME", "name")))
        {
            if (controls.GetValueOrDefault(keyword) is { } text)
            {
                var (address, length) = ArgumentNode(text, null);
                arguments.Add(new TreeExpression.NamedArgument(parameter, address));
                arguments.Add(new TreeExpression.NamedArgument(parameter + "Length", length ?? throw Unsupported($"INQUIRE with {keyword} that is not of type CHARACTER")));
            }
        }

        Finish(OnIOFromHere(byFile ? "InquireFile" : "InquireUnit", arguments), controls);
    }

    // A specifier whose value is text, as a named argument; nothing where
    // the statement leaves the specifier out.
    private TreeExpression[] Specifier(Dictionary<string, Expression?> controls, string keyword, string parameter) =>
        controls.GetValueOrDefault(keyword) is { } value ? [new TreeExpression.NamedArgument(parameter, Bytes(value))] : [];

    // A format as a span of bytes. A character array named whole is the
    // format its elements make end to end (12.4), and not its first.
    private TreeExpression FormatBytes(Expression format)
    {
        if (format is Expression.Name name && _table.Find(name.Identifier) is { Kind: SymbolKind.Variable, IsArray: true, Type.Type: DataType.Character } array)
        {
            return new TreeExpression.Bytes(new TreeExpression.Local(Local(array)), WholeSize(array));
        }

        _typer ??= new ExpressionTyper(_table);
        return _typer.ResolveType(format, _line, null) == DataType.Integer ? AssignedFormat(format) : Bytes(format);
    }

    // A format given by an integer variable is that of the FORMAT
    // statement whose label an ASSIGN gave the variable (10.3): the
    // variable holds the label's number, and is tested against each label
    // of a FORMAT statement that an ASSIGN of the method gives it. The
    // language has it hold one of them, so the last is not tested for.
    private TreeExpression AssignedFormat(Expression format)
    {
        if (format is not Expression.Name { Identifier: var variable })
        {
            throw Unsupported("a format given by an integer that is not a variable");
        }

        var labels = GetAssigned(variable).Where(_formats.ContainsKey).ToList();
        if (labels.Count == 0)
        {
            throw Fault($"The format is the variable {variable}, and no ASSIGN of the program unit gives it the label of a FORMAT statement.");
        }

        var held = Value(format).Node;
        TreeExpression chosen = new TreeExpression.Utf8(_formats[labels[^1]]);
        for (var index = labels.Count - 2; index >= 0; index--)
        {
            chosen = new TreeExpression.Conditional(
                new TreeExpression.Binary(TreeExpression.Operation.Equal, held, new TreeExpression.Integer(labels[index])),
                new TreeExpression.Utf8(_formats[labels[index]]),
                chosen);
        }

        return labels.Count == 1 ? chosen : new TreeExpression.Grouped(chosen);
    }

    // A character value as a span of bytes: a constant as its literal, and
    // anything else as its address and length.
    private TreeExpression Bytes(Expression value)
    {
        if (_evaluator.TryEvaluate(value, _line) is Constant.Character constant && constant.Value.All(character => character <= '\u007f'))
        {
            return new TreeExpression.Utf8(constant.Value);
        }

        var (address, length) = ArgumentNode(value, null);
        return length is null
            ? throw Unsupported("a specifier that is not of type CHARACTER")
            : new TreeExpression.Bytes(address, length);
    }

    // A statement with ERR= or END= goes to that label where it fails or
    // meets the end of its file, and does not end the program for it
    // (12.6). The status is above zero for a failure and below it for the
    // end of the file. It is kept, given to IOSTAT where the statement has
    // one, and tested; what neither label answers for ends the program as
    // before, unless IOSTAT has it.
    private void Finish(TreeExpression call, Dictionary<string, Expression?> controls)
    {
        var onError = GetJumpLabel(controls, "ERR");
        var onEnd = GetJumpLabel(controls, "END");
        var given = controls.GetValueOrDefault("IOSTAT");
        if (onError is null && onEnd is null)
        {
            _body.Add(given is not null
                ? new TreeStatement.Assign(Target(given).Node, call)
                : new TreeStatement.Evaluate(OnIO("Require", call)));
            return;
        }

        var status = new TreeExpression.Local(string.Create(CultureInfo.InvariantCulture, $"_status{++_tests}"));
        _body.Add(new TreeStatement.Declare("int", status.Name, call));
        if (given is not null)
        {
            _body.Add(new TreeStatement.Assign(Target(given).Node, status));
        }

        var branches = new List<TreeStatement.Branch>();
        if (onError is { } failed)
        {
            branches.Add(new TreeStatement.Branch(new TreeExpression.Binary(TreeExpression.Operation.Greater, status, Zero), [Jump(failed)]));
        }

        if (onEnd is { } ended)
        {
            branches.Add(new TreeStatement.Branch(new TreeExpression.Binary(TreeExpression.Operation.Less, status, Zero), [Jump(ended)]));
        }

        if (given is null)
        {
            branches.Add(new TreeStatement.Branch(null, [new TreeStatement.Evaluate(OnIO("Require", status))]));
        }

        _body.Add(new TreeStatement.If(branches));
    }

    // The label an ERR= or an END= names, or nothing where the statement
    // has no such specifier.
    private int? GetJumpLabel(Dictionary<string, Expression?> controls, string keyword) => controls.GetValueOrDefault(keyword) switch
    {
        null => null,
        Expression.Literal { Type: DataType.Integer } label => int.Parse(label.Text, CultureInfo.InvariantCulture),
        _ => throw Fault($"{keyword}= names a statement label, and is given something else."),
    };

    // A format given as a label is the text of the FORMAT statement that
    // has the label, and is passed on as the character constant it could
    // have been written as. An asterisk, which is no expression, and a
    // character expression stay as they are.
    private Expression? ResolveFormat(Expression? format)
    {
        if (format is Expression.Literal { Type: DataType.Integer } label)
        {
            return _formats.TryGetValue(int.Parse(label.Text, CultureInfo.InvariantCulture), out var text)
                ? new Expression.Literal(DataType.Character, "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'")
                : throw Fault($"The format is the label {label.Text}, and no FORMAT statement of the unit has it.");
        }

        return format;
    }

    private void WriteTransfer(string statement, IReadOnlyList<IOControl> controlList, IReadOnlyList<IOItem> items, bool isRead)
    {
        var controls = isRead
            ? Controls(statement, controlList, "UNIT", "FMT", "REC", "IOSTAT", "ERR", "END")
            : Controls(statement, controlList, "UNIT", "FMT", "REC", "IOSTAT", "ERR");
        if (controls.TryGetValue("FMT", out var format))
        {
            format = ResolveFormat(format);

            // A record number goes with a format and a file: the language
            // has neither list-directed transfer by record nor a record
            // number for a character variable.
            var text = TextUnit(controls, isRead);
            var numbered = controls.GetValueOrDefault("REC");
            if (numbered is not null && (format is null || text.Length != 1))
            {
                throw Unsupported("a record number in list-directed input or output, or on a character variable");
            }

            WriteText(text, format, numbered, items, isRead, controls);
            return;
        }

        var unit = Unit(controls);

        // The record goes by name, and the same call without it is the
        // next record of a file read or written in sequence.
        var begin = isRead ? "ReadUnformatted" : "WriteUnformatted";
        _body.Add(new TreeStatement.Evaluate(controls.GetValueOrDefault("REC") is { } record
            ? OnIOFromHere(begin, unit, new TreeExpression.NamedArgument("record", StoredNode(Value(record), DataType.Integer)))
            : OnIOFromHere(begin, unit)));
        WriteItems(items, isRead ? "Get" : "Put");
        Finish(OnIO(isRead ? "EndRead" : "EndWrite"), controls);
    }

    // The unit of a statement that transfers text. An asterisk is the unit
    // a program starts with for that direction: 5 to read, 6 to write. A
    // character value is an internal file, and is given as its address,
    // the length of a record and the number of records.
    private TreeExpression[] TextUnit(Dictionary<string, Expression?> controls, bool isRead)
    {
        if (controls.GetValueOrDefault("UNIT") is not { } unit)
        {
            return [new TreeExpression.Integer(isRead ? 5 : 6)];
        }

        _typer ??= new ExpressionTyper(_table);
        if (_typer.ResolveArgumentType(unit, new SourceLocation(_line, null)) != DataType.Character)
        {
            var number = Value(unit);
            return number.Type == DataType.Integer
                ? [number.Node]
                : throw Unsupported("input or output on a unit that is not an integer");
        }

        // A character variable is an internal file: a record for each
        // element, of the element's length.
        if (unit is Expression.Name name && _table.Find(name.Identifier) is { Kind: SymbolKind.Variable, IsArray: true } array)
        {
            return [new TreeExpression.Local(Local(array)), GetLengthNode(array), WholeSize(array, asBytes: false)];
        }

        var (address, length) = ArgumentNode(unit, null);
        return [address, length!, One];
    }

    // A statement that transfers text: a call that begins it with the
    // unit, the format where it has one and the record where it names
    // one, one for each item, typed as the item is, and one that ends it.
    private void WriteText(TreeExpression[] unit, Expression? format, Expression? record, IReadOnlyList<IOItem> items, bool isRead, Dictionary<string, Expression?> controls)
    {
        // An asterisk for the format is list-directed: the items' own types
        // say how each is written or read. A unit given by its number is
        // one value; a character variable, which is no file, is three.
        var method = (isRead ? "Read" : "Write") + (format is null ? "List" : "Formatted");
        TreeExpression[] arguments = format is null ? unit : [.. unit, FormatBytes(format)];
        if (record is not null)
        {
            // By name, as an unformatted statement gives it.
            arguments = [.. arguments, new TreeExpression.NamedArgument("record", StoredNode(Value(record), DataType.Integer))];
        }

        _body.Add(new TreeStatement.Evaluate(unit.Length == 1 ? OnIOFromHere(method, arguments) : OnIO(method, arguments)));
        WriteTextItems(items, isRead);
        Finish(OnIO(isRead ? "EndRead" : "EndWrite"), controls);
    }

    private void WriteTextItems(IReadOnlyList<IOItem> items, bool isRead)
    {
        var method = isRead ? "Read" : "Write";
        foreach (var item in items)
        {
            switch (item)
            {
                case IOItem.Value { Expression: Expression.Name name } when _table.Find(name.Identifier) is { Kind: SymbolKind.Variable, IsArray: true } array:

                    var count = WholeSize(array, asBytes: false);
                    var whole = new TreeExpression.Local(Local(array));
                    _body.Add(new TreeStatement.Evaluate(array.Type!.Type switch
                    {
                        DataType.Character => OnIO(method, whole, GetLengthNode(array), count),
                        DataType.Logical => OnIO(method + "Logicals", whole, count),
                        _ => OnIO(method, whole, count),
                    }));
                    break;

                case IOItem.Value value:
                    _typer ??= new ExpressionTyper(_table);
                    var type = _typer.ResolveType(value.Expression, _line, null);

                    if (type == DataType.Character)
                    {
                        var (text, length) = ArgumentNode(value.Expression, null);
                        _body.Add(new TreeStatement.Evaluate(OnIO(method, text, length!)));
                    }
                    else if (!isRead)
                    {
                        _body.Add(new TreeStatement.Evaluate(OnIO("Write", Value(value.Expression).Node)));
                    }
                    else
                    {
                        var address = ArgumentNode(value.Expression, null).Address;
                        _body.Add(new TreeStatement.Evaluate(OnIO(type == DataType.Logical ? "ReadLogical" : "Read", address)));
                    }

                    break;

                case IOItem.ImpliedDo loop:
                    var textLoop = CountedLoop(new Statement.Do(null, loop.ControlVariable, loop.First, loop.Last, loop.Step));
                    _body.Begin();
                    WriteTextItems(loop.Items, isRead);
                    _body.Add(textLoop(_body.End()));
                    break;
            }
        }
    }

    private void WriteItems(IReadOnlyList<IOItem> items, string method)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                // A whole array is all its elements, in the order they lie.
                case IOItem.Value { Expression: Expression.Name name } when _table.Find(name.Identifier) is { Kind: SymbolKind.Variable, IsArray: true } array:
                    _body.Add(new TreeStatement.Evaluate(OnIO(method, new TreeExpression.Local(Local(array)), WholeSize(array), SwapSize(array.Type!.Type))));
                    break;

                case IOItem.Value value:
                    _typer ??= new ExpressionTyper(_table);
                    var type = _typer.ResolveType(value.Expression, _line, null);
                    var (address, length) = ArgumentNode(value.Expression, null);
                    var bytes = length ?? new TreeExpression.Integer(type.GetStorageSize());
                    _body.Add(new TreeStatement.Evaluate(OnIO(method, address, bytes, SwapSize(type))));
                    break;

                case IOItem.ImpliedDo loop:
                    var itemLoop = CountedLoop(new Statement.Do(null, loop.ControlVariable, loop.First, loop.Last, loop.Step));
                    _body.Begin();
                    WriteItems(loop.Items, method);
                    _body.Add(itemLoop(_body.End()));
                    break;
            }
        }
    }

    // The bytes of an unformatted item that a byte order turns round as
    // one: text is left as it is, a number is turned round whole, and a
    // complex value is two numbers, each turned round by itself. The
    // runtime is told with every item, so that it can serve a file in the
    // other byte order without the item saying more.
    private static TreeExpression.Integer SwapSize(DataType type) =>
        new(type == DataType.Character ? 1 : type.GetNumberSize());

    // The bytes a whole array takes, or the elements it has, which for a
    // dummy argument may be known only when the program runs.
    private TreeExpression.Product WholeSize(Symbol array, bool asBytes = true)
    {
        long known = !asBytes || array.Type!.Type == DataType.Character ? 1 : array.Type.Type.GetStorageSize();
        var factors = new List<TreeExpression>();

        if (asBytes && array.Type!.Type == DataType.Character)
        {
            var length = GetLengthNode(array);
            if (KnownNumber(length) is { } constant)
            {
                known *= constant;
            }
            else
            {
                factors.Add(Group(length));
            }
        }

        foreach (var bound in array.Dimensions)
        {
            if (ConstantExtent(bound) is { } extent)
            {
                known *= extent;
            }
            else if (bound.Upper is null)
            {
                throw Unsupported("an array of assumed size in an input or output list");
            }
            else
            {
                var upper = Value(bound.Upper).Node;
                factors.Add(bound.Lower is null
                    ? AtLeast(upper, Level.Unary)
                    : new TreeExpression.Grouped(Add(Plus(upper), Minus(Value(bound.Lower).Node), Plus(One))));
            }
        }

        if (known != 1 || factors.Count == 0)
        {
            factors.Insert(0, new TreeExpression.Integer(known));
        }

        return new TreeExpression.Product(factors);
    }
}
