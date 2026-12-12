using System.Globalization;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Writes each statement over arrays of a program unit as the loops of
/// FORTRAN 77 it stands for: <c>Z(I:J, C) = Z(I:J, C) + Z(I:J, D)</c>
/// becomes a <c>DO</c> over the elements, with a variable of its own. It
/// is done once the unit's names are known and before anything else looks
/// at the unit, so that what checks, summarizes and writes a unit meets
/// only what FORTRAN 77 has.
/// </summary>
/// <remarks>
/// <para>
/// It asks one thing of each array in a statement, its element at a
/// place in the loops, and knows nothing else of it. An array answers
/// from its bounds and a section from the subscripts it was written
/// with. The loops run over the subscripts of what is stored to, the
/// first dimension innermost, as the elements lie.
/// </para>
/// <para>
/// The language has the right side worked out before anything is stored.
/// So a single value in the statement that is not plainly the same at
/// every turn, an element or what a function gives, is read once into a
/// variable before the loops. Where the array stored to stands on the
/// right as well, the loops are right as they are only if each such
/// section is the stored one or lies apart from it; any other wants a
/// copy first, which is not written yet, and the statement is refused.
/// </para>
/// <para>
/// <c>PENDING.md</c>, <em>Arrays of the next language: the design to
/// build from</em>, has the design this is the first part of.
/// </para>
/// </remarks>
internal sealed class ArrayStatementLowering
{
    private static readonly Expression One = new Expression.Literal(DataType.Integer, "1");
    private static readonly Expression Zero = new Expression.Literal(DataType.Integer, "0");

    private readonly SymbolTable _table;
    private readonly ExpressionTyper _typer;
    private readonly ConstantEvaluator _constants;
    private readonly HashSet<string> _equivalenced;

    // The variables made for the loops and for values read beforehand,
    // each with its type, in the order they were made.
    private readonly List<(string Name, DataType Type, bool IsTemporary)> _made = [];
    private bool _hasLowered;

    private ArrayStatementLowering(SymbolTable table)
    {
        _table = table;
        _typer = new ExpressionTyper(table);
        _constants = new ConstantEvaluator(table);
        _equivalenced = table.Equivalences
            .SelectMany(set => set)
            .SelectMany(NameWalker.NamesIn)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Gives a unit with its statements over arrays written as loops, or nothing where it has none.</summary>
    /// <param name="table">The names of the unit as it was read.</param>
    /// <exception cref="FortranAnalysisException">A statement over arrays is malformed, its shapes do not agree, or it is of a kind not handled yet.</exception>
    public static ProgramUnit? TryLower(SymbolTable table)
    {
        var lowering = new ArrayStatementLowering(table);
        var body = lowering.LowerBody(table.Unit.Body);
        return lowering._hasLowered ? table.Unit with { Body = lowering.DeclareMade(body) } : null;
    }

    private static FixedFormStatement ToPlain(FixedFormStatement source) =>
        source with { Label = null, LeadingComments = [], InteriorComments = [] };

    private static Expression.Binary Add(Expression left, Expression right) => new(BinaryOperator.Add, left, right);

    private static Expression.Binary Subtract(Expression left, Expression right) => new(BinaryOperator.Subtract, left, right);

    // Whether an expression is plainly the same at every turn of the
    // loops: it reads no element and calls nothing.
    private static bool IsStable(Expression expression) => expression switch
    {
        Expression.Literal or Expression.ComplexLiteral or Expression.Name => true,
        Expression.Unary unary => IsStable(unary.Operand),
        Expression.Binary binary => IsStable(binary.Left) && IsStable(binary.Right),
        Expression.Parenthesized parenthesized => IsStable(parenthesized.Inner),
        _ => false,
    };

    private List<Construct> LowerBody(IReadOnlyList<Construct> body)
    {
        var lowered = new List<Construct>();
        foreach (var written in body)
        {
            var construct = written switch
            {
                Construct.Simple simple => simple with { Statement = LowerFunctions(simple.Statement) },
                Construct.If block => block with { Branches = [.. block.Branches.Select(branch => branch with { Header = LowerFunctions(branch.Header) })] },
                Construct.Loop loop => loop with { Header = LowerFunctions(loop.Header) },
                _ => written,
            };
            switch (construct)
            {
                case Construct.Simple { Statement: { Statement: Statement.Assignment assignment } parsed } when IsArray(assignment.Target):
                    lowered.AddRange(LowerAssignment(assignment, parsed.Source, parsed.Source));
                    break;
                case Construct.Simple { Statement: { Statement: Statement.LogicalIf { Body: Statement.Assignment guarded } test } parsed } when IsArray(guarded.Target):
                    // A logical IF holds one statement, and the loops are
                    // several: it becomes a block.
                    var plain = ToPlain(parsed.Source);
                    lowered.Add(new Construct.If(
                        [new IfBranch(new ParsedStatement(new Statement.BlockIf(test.Condition), parsed.Source), LowerAssignment(guarded, plain, plain))],
                        new ParsedStatement(new Statement.EndIf(), plain)));
                    break;
                case Construct.Simple { Statement: { Statement: Statement.Call call } parsed } when call.Arguments.Any(IsMade):
                    lowered.AddRange(LowerCall(call, parsed.Source, parsed.Source));
                    break;
                case Construct.Simple { Statement: { Statement: Statement.LogicalIf { Body: Statement.Call guarded } test } parsed } when guarded.Arguments.Any(IsMade):
                    var bare = ToPlain(parsed.Source);
                    lowered.Add(new Construct.If(
                        [new IfBranch(new ParsedStatement(new Statement.BlockIf(test.Condition), parsed.Source), LowerCall(guarded, bare, bare))],
                        new ParsedStatement(new Statement.EndIf(), bare)));
                    break;
                case Construct.Simple { Statement: { Statement: Statement.Read or Statement.Write or Statement.Print } transfer }:
                    lowered.Add(new Construct.Simple(LowerItems(transfer)));
                    break;
                case Construct.If block:
                    lowered.Add(block with { Branches = [.. block.Branches.Select(branch => branch with { Body = LowerBody(branch.Body) })] });
                    break;
                case Construct.Loop loop:
                    if (loop.EndsAtLabel && loop.Body is [.., Construct.Simple { Statement.Statement: Statement.Assignment last }] && IsArray(last.Target))
                    {
                        throw new SourceLocation(loop.End.Source.Line, null).Error(
                            "A statement over arrays is the labelled statement a DO loop ends at, which is not handled yet; end the loop with END DO or a CONTINUE.");
                    }

                    // A loop that ends at a labelled statement has that
                    // statement as its last and as its end, and the two
                    // are to stay one.
                    var turned = LowerBody(loop.Body);
                    lowered.Add(loop with { Body = turned, End = loop.EndsAtLabel ? GetLast(turned) ?? loop.End : loop.End });
                    break;
                default:
                    lowered.Add(construct);
                    break;
            }
        }

        return lowered;
    }

    private static ParsedStatement? GetLast(List<Construct> body) => body switch
    {
        [.., Construct.Simple simple] => simple.Statement,
        [.., Construct.Loop { EndsAtLabel: true } inner] => inner.End,
        _ => null,
    };

    // A call with each argument that is an array worked out, what
    // TRANSFER gives or an array written out, given as a temporary
    // array that holds it. The procedure has a copy, as the language
    // has it: what it stores there is gone when it returns.
    private List<Construct> LowerCall(Statement.Call call, FixedFormStatement first, FixedFormStatement source)
    {
        var at = new SourceLocation(source.Line, null);
        if (call.ReturnLabels.Count > 0)
        {
            throw at.Error($"The call of {call.Name} has an array worked out among its arguments and labels to return to, which is not handled yet.");
        }

        var before = new List<Statement>();
        var temporaries = new List<string>();
        var arguments = call.Arguments
            .Select(argument => IsMade(argument) ? new Expression.Name(Materialize(argument, before, temporaries, at).Symbol.Name) : argument)
            .ToList();
        before.Add(call with { Arguments = arguments });
        return ToConstructs(before.Concat(Release(temporaries)), first, ToPlain(source));
    }

    private static IEnumerable<Statement> Release(List<string> temporaries) =>
        temporaries.AsEnumerable().Reverse().Select(Statement (temporary) => new Statement.ReleaseTemporary(temporary));

    // Statements one after another, the first with the label and the
    // comments of the statement they were written for.
    private static List<Construct> ToConstructs(IEnumerable<Statement> statements, FixedFormStatement first, FixedFormStatement plain) =>
        [.. statements.Select(Construct (statement, index) => new Construct.Simple(new ParsedStatement(statement, index == 0 ? first : plain)))];

    private bool IsTransfer(Expression expression) => expression is Expression.Reference { Identifier: "TRANSFER" } && IsIntrinsic("TRANSFER");

    // Whether an expression is an array that has to be worked out into
    // memory of its own before it can be used.
    private bool IsMade(Expression expression) => expression is Expression.ArrayConstructor || IsTransfer(expression);

    // An array worked out into a temporary array, with the statements
    // that take its memory and fill it.
    private ArrayOperand Materialize(Expression expression, List<Statement> before, List<string> temporaries, SourceLocation at)
    {
        _hasLowered = true;
        Expression.Literal ToNumber(long value) => new(DataType.Integer, value.ToString(CultureInfo.InvariantCulture));
        ArrayOperand Take(DataType type, Expression count)
        {
            if (type == DataType.Character)
            {
                throw at.Error("An array of text worked out in a statement is not handled yet.");
            }

            var name = MakeName("T", type, isTemporary: true);
            temporaries.Add(name);
            before.Add(new Statement.TakeTemporary(name, count));
            var symbol = new Symbol(name, SymbolKind.Variable, new TypeSpecification(type, null), false, [new DimensionBound(null, null)], null, false, false, false, false, false, false, null, at.Line);
            return new ArrayOperand(symbol, [new Subscript(One, count, null, IsAxis: true)]);
        }

        if (expression is Expression.ArrayConstructor constructor)
        {
            if (constructor.Items.Count == 0)
            {
                throw at.Error("An array constructor with nothing in it has no type.");
            }

            if (constructor.Items.Any(HasArray))
            {
                throw at.Error("An array among the values of an array constructor is not handled yet; each is a single value.");
            }

            var items = constructor.Items.Select(item => LowerFunctions(item, at)).ToList();
            var written = Take(_typer.ResolveType(items[0], at), ToNumber(items.Count));
            before.AddRange(items.Select(Statement (item, index) =>
                new Statement.Assignment(new Expression.Reference(written.Symbol.Name, [ToNumber(index + 1)]), item)));
            return written;
        }

        var transfer = (Expression.Reference)expression;
        if (transfer.Arguments.Count != 3)
        {
            throw at.Error("TRANSFER is taken with its size given, TRANSFER ( SOURCE, MOLD, SIZE ); what it gives without one is not handled yet.");
        }

        var source = GetOperand(transfer.Arguments[0], at)
            ?? throw at.Error("TRANSFER is taken of an array or a section of one; of a single value or an expression it is not handled yet.");
        if (source.Subscripts.Count(subscript => subscript.IsAxis) != 1 || source.Subscripts.Single(subscript => subscript.IsAxis).Step is not null)
        {
            throw at.Error("TRANSFER is taken of elements that lie together in one dimension; of any other section it is not handled yet.");
        }

        // The mold says the type and nothing else: none of its values is
        // looked at.
        var mold = transfer.Arguments[1];
        var type = mold switch
        {
            Expression.ArrayConstructor { Items: [var item, ..] } => _typer.ResolveType(item, at),
            _ when GetOperand(mold, at) is { } array => array.Symbol.Type!.Type,
            _ => _typer.ResolveType(mold, at),
        };
        var running = source.Subscripts.Single(subscript => subscript.IsAxis);
        var size = LowerFunctions(transfer.Arguments[2], at);
        var given = Take(type, size);
        before.Add(new Statement.TransferStorage(
            new Expression.Reference(given.Symbol.Name, [One]),
            size,
            new Expression.Reference(source.Symbol.Name, [.. source.Subscripts.Select(subscript => LowerFunctions(subscript.First, at))]),
            Fold(LowerFunctions(GetCount(running, at), at), at)));
        return given;
    }

    // How many elements a dimension that runs has.
    private Expression GetCount(Subscript running, SourceLocation at) => running.Step is not null
        ? new Expression.Binary(BinaryOperator.Divide, Add(Subtract(running.Last, running.First), running.Step), running.Step)
        : ToLinear(running.First, at) is { IsConstant: true, Constant: 1 }
            ? running.Last
            : Add(Subtract(running.Last, running.First), One);

    // A statement that reads or writes, with each section in its list
    // as the implied DO over its elements that FORTRAN 77 writes.
    private ParsedStatement LowerItems(ParsedStatement parsed)
    {
        var at = new SourceLocation(parsed.Source.Line, null);
        bool IsSection(IOItem item) => item switch
        {
            IOItem.Value value => value.Expression is not Expression.Name && HasArray(value.Expression),
            IOItem.ImpliedDo loop => loop.Items.Any(IsSection),
            _ => false,
        };

        IReadOnlyList<IOItem> Lower(IReadOnlyList<IOItem> items) =>
        [
            .. items.Select(IOItem (item) => item switch
            {
                IOItem.Value value when IsSection(value) => LowerItem(
                    GetOperand(value.Expression, at) ?? throw at.Error("An expression of arrays in a list that is read or written is not handled yet; a section by itself is."),
                    at),
                IOItem.ImpliedDo loop => loop with { Items = Lower(loop.Items) },
                _ => item,
            }),
        ];

        return parsed.Statement switch
        {
            Statement.Read read when read.Items.Any(IsSection) => parsed with { Statement = read with { Items = Lower(read.Items) } },
            Statement.Write write when write.Items.Any(IsSection) => parsed with { Statement = write with { Items = Lower(write.Items) } },
            Statement.Print print when print.Items.Any(IsSection) => parsed with { Statement = print with { Items = Lower(print.Items) } },
            _ => parsed,
        };
    }

    // The elements of a section in the order they lie, the first
    // dimension innermost.
    private IOItem LowerItem(ArrayOperand operand, SourceLocation at)
    {
        _hasLowered = true;
        var loops = new List<(string Variable, Subscript Axis)>();
        var subscripts = new List<Expression>();
        foreach (var subscript in operand.Subscripts)
        {
            if (subscript.IsAxis)
            {
                loops.Add((MakeName("I", DataType.Integer), subscript));
                subscripts.Add(new Expression.Name(loops[^1].Variable));
            }
            else
            {
                subscripts.Add(LowerFunctions(subscript.First, at));
            }
        }

        IOItem item = new IOItem.Value(new Expression.Reference(operand.Symbol.Name, subscripts));
        foreach (var (variable, axis) in loops)
        {
            item = new IOItem.ImpliedDo([item], variable, axis.First, axis.Last, axis.Step);
        }

        return item;
    }

    // A statement with each function over a section in it given as the
    // runtime takes one: the first element, how many, and how far apart
    // they lie in the array.
    private ParsedStatement LowerFunctions(ParsedStatement parsed)
    {
        // A statement that names no such function is left the object
        // it is: what was noted of it by that stays true.
        if (!NameWalker.NamesIn(parsed.Statement).Any(Intrinsics.IsOverArray))
        {
            return parsed;
        }

        var at = new SourceLocation(parsed.Source.Line, null);
        return parsed with { Statement = SyntaxRewriter.Rewrite(parsed.Statement, expression => LowerFunctions(expression, at)) };
    }

    private Expression LowerFunctions(Expression expression, SourceLocation at) =>
        SyntaxRewriter.Rewrite(expression, part => part is Expression.Reference call && Intrinsics.IsOverArray(call.Identifier) && IsIntrinsic(call.Identifier)
            ? LowerFunction(call, at)
            : null);

    private Expression.Reference LowerFunction(Expression.Reference call, SourceLocation at)
    {
        _hasLowered = true;
        var name = call.Identifier;
        var isPlace = name is "MAXLOC" or "MINLOC";
        if (isPlace && call.Arguments.Count == 1)
        {
            throw at.Error($"{name} with no dimension gives an array of places, which is not handled yet; {name} ( X, 1 ) gives the place in an array of one dimension.");
        }

        if (call.Arguments.Count != (isPlace ? 2 : 1) || (isPlace && ToLinear(call.Arguments[1], at) is not { IsConstant: true, Constant: 1 }))
        {
            throw at.Error($"{name} is taken over one dimension with nothing left out; a dimension other than the first, or a mask, is not handled yet.");
        }

        var operand = GetOperand(call.Arguments[0], at) ?? throw at.Error(HasArray(call.Arguments[0])
            ? $"{name} of an expression of arrays is not handled yet; it is taken of an array or a section of one."
            : $"{name} is taken of an array or a section of one.");
        if (operand.Subscripts.Count(subscript => subscript.IsAxis) != 1)
        {
            throw at.Error($"{name} over more than one dimension is not handled yet.");
        }

        // What lies between one element of the section and the next: its
        // step, times the elements of every dimension before the one
        // that runs.
        var running = operand.Subscripts.Single(subscript => subscript.IsAxis);
        var stride = running.Step ?? One;
        foreach (var (bound, subscript) in operand.Symbol.Dimensions.Zip(operand.Subscripts))
        {
            if (subscript.IsAxis)
            {
                break;
            }

            var extent = bound.Lower is null ? bound.Upper! : Add(Subtract(bound.Upper!, bound.Lower), One);
            stride = new Expression.Binary(BinaryOperator.Multiply, stride, extent);
        }

        var count = GetCount(running, at);
        var first = new Expression.Reference(operand.Symbol.Name, [.. operand.Subscripts.Select(subscript => LowerFunctions(subscript.First, at))]);
        return call with { Arguments = [first, Fold(LowerFunctions(count, at), at), Fold(LowerFunctions(stride, at), at)] };
    }

    // A whole-number expression as the number it is, where it is one
    // whatever the variables in it are.
    private Expression Fold(Expression expression, SourceLocation at) =>
        ToLinear(expression, at) is { IsConstant: true, Constant: >= 0 } known
            ? new Expression.Literal(DataType.Integer, known.Constant.ToString(CultureInfo.InvariantCulture))
            : expression;

    // The loops of one assignment, with what is read before them. The
    // first statement written carries the label and the comments of the
    // assignment.
    private List<Construct> LowerAssignment(Statement.Assignment assignment, FixedFormStatement first, FixedFormStatement source)
    {
        _hasLowered = true;
        var plain = ToPlain(source);
        var at = new SourceLocation(source.Line, null);
        var prelude = new List<Statement>();
        var target = Stabilize(GetOperand(assignment.Target, at) ?? throw at.Error("An array is expected on the left."), prelude, target: null, at);

        // A loop for each dimension of what is stored to. One whose
        // subscripts are one apart runs over them; any other counts from
        // nothing, and its subscript is worked out from the count.
        var loops = new List<LoopAxis>();
        var subscripts = new List<Expression>();
        foreach (var subscript in target.Subscripts)
        {
            if (!subscript.IsAxis)
            {
                subscripts.Add(subscript.First);
                continue;
            }

            var variable = new Expression.Name(MakeName("I", DataType.Integer));
            if (subscript.Step is null)
            {
                loops.Add(new LoopAxis(variable, subscript, subscript.First, subscript.Last));
                subscripts.Add(variable);
            }
            else
            {
                var count = new Expression.Binary(BinaryOperator.Divide, Add(Subtract(subscript.Last, subscript.First), subscript.Step), subscript.Step);
                loops.Add(new LoopAxis(variable, subscript, Zero, Subtract(count, One)) { IsCounted = true });
                subscripts.Add(Add(subscript.First, new Expression.Binary(BinaryOperator.Multiply, variable, subscript.Step)));
            }
        }

        var context = new Context(target, loops, prelude, at);
        var value = ToElement(assignment.Value, context);
        var element = new Expression.Reference(target.Symbol.Name, subscripts);
        Construct ToSimple(Statement statement) => new Construct.Simple(new ParsedStatement(statement, plain));
        Construct Nest(params Statement[] body)
        {
            Construct nested = null!;
            IReadOnlyList<Construct> inner = [.. body.Select(ToSimple)];
            foreach (var loop in loops)
            {
                nested = new Construct.Loop(
                    new ParsedStatement(new Statement.Do(null, loop.Variable.Identifier, loop.From, loop.To, null), plain),
                    inner,
                    new ParsedStatement(new Statement.EndDo(), plain));
                inner = [nested];
            }

            return nested;
        }

        var lowered = prelude.Select(ToSimple).ToList();
        if (!context.NeedsCopy)
        {
            lowered.Add(Nest(new Statement.Assignment(element, value)));
        }
        else
        {
            // What is read may be what an earlier turn stored. So every
            // value is worked out into a temporary array first, and
            // stored from there, as the language has it.
            if (target.Symbol.Type!.Type == DataType.Character)
            {
                throw at.Error($"{target.Symbol.Name} is text, and is stored to from another section of itself, which wants a copy first; that is not handled yet for text.");
            }

            var copy = MakeName("T", target.Symbol.Type.Type, isTemporary: true);
            var place = new Expression.Name(MakeName("I", DataType.Integer));
            var kept = new Expression.Reference(copy, [place]);
            var count = loops
                .Select(Expression (loop) => Add(loop.IsCounted ? loop.To : Subtract(loop.To, loop.From), One))
                .Aggregate((all, extent) => new Expression.Binary(BinaryOperator.Multiply, all, extent));
            var step = new Statement.Assignment(place, Add(place, One));
            lowered.Add(ToSimple(new Statement.TakeTemporary(copy, Fold(count, at))));
            lowered.Add(ToSimple(new Statement.Assignment(place, Zero)));
            lowered.Add(Nest(step, new Statement.Assignment(kept, value)));
            lowered.Add(ToSimple(new Statement.Assignment(place, Zero)));
            lowered.Add(Nest(step, new Statement.Assignment(element, kept)));
            lowered.Add(ToSimple(new Statement.ReleaseTemporary(copy)));
        }

        lowered.AddRange(Release(context.Temporaries).Select(ToSimple));

        lowered[0] = lowered[0] switch
        {
            Construct.Simple simple => simple with { Statement = simple.Statement with { Source = first } },
            Construct.Loop loop => loop with { Header = loop.Header with { Source = first } },
            var other => other,
        };
        return lowered;
    }

    // The single value an expression has at one turn of the loops.
    private Expression ToElement(Expression expression, Context context)
    {
        if (IsMade(expression))
        {
            return ToElement(Materialize(expression, context.Prelude, context.Temporaries, context.At), context);
        }

        if (GetOperand(expression, context.At) is { } operand)
        {
            return ToElement(Stabilize(operand, context.Prelude, context.Target, context.At), context);
        }

        if (!HasArray(expression))
        {
            return Stabilize(expression, context.Prelude, context.Target, context.At);
        }

        return expression switch
        {
            Expression.Unary unary => unary with { Operand = ToElement(unary.Operand, context) },
            Expression.Binary binary => binary with { Left = ToElement(binary.Left, context), Right = ToElement(binary.Right, context) },
            Expression.Parenthesized parenthesized => parenthesized with { Inner = ToElement(parenthesized.Inner, context) },
            Expression.Reference call when IsIntrinsic(call.Identifier) =>
                call with { Arguments = [.. call.Arguments.Select(argument => ToElement(argument, context))] },
            Expression.Reference call when _table.Find(call.Identifier) is { IsArray: true } =>
                throw context.At.Error($"An array is a subscript of {call.Identifier}, which is not handled yet."),
            Expression.Reference call =>
                throw context.At.Error($"A section of an array is given to {call.Identifier} in a statement over arrays, which is not handled yet."),
            _ => throw context.At.Error("A section of an array stands where it is not handled yet."),
        };
    }

    // The element of an array or a section at one turn of the loops. Its
    // dimensions that run are matched with those of what is stored to, in
    // order.
    private Expression.Reference ToElement(ArrayOperand operand, Context context)
    {
        var axes = operand.Subscripts.Count(subscript => subscript.IsAxis);
        if (axes != context.Loops.Count)
        {
            throw context.At.Error(
                $"{operand.Symbol.Name} has {axes} dimension(s) here, and what is stored to has {context.Loops.Count}: the shapes do not agree.");
        }

        context.NeedsCopy |= IsCopyNeeded(operand, context);
        var subscripts = new List<Expression>();
        var axis = 0;
        foreach (var subscript in operand.Subscripts)
        {
            if (!subscript.IsAxis)
            {
                subscripts.Add(subscript.First);
                continue;
            }

            var loop = context.Loops[axis++];
            RequireSameExtent(operand, subscript, loop, axis, context.At);
            subscripts.Add(GetSubscript(subscript, loop, context.At));
        }

        return new Expression.Reference(operand.Symbol.Name, subscripts);
    }

    // The subscript of a dimension that runs, at a turn of its loop: its
    // first and so many steps on.
    private Expression GetSubscript(Subscript subscript, LoopAxis loop, SourceLocation at)
    {
        if (loop.IsCounted)
        {
            return Add(subscript.First, subscript.Step is null ? loop.Variable : new Expression.Binary(BinaryOperator.Multiply, loop.Variable, subscript.Step));
        }

        // The loop runs over the subscripts of what is stored to, so the
        // turn is its variable less the first of those.
        if (subscript.Step is not null)
        {
            return Add(subscript.First, new Expression.Binary(BinaryOperator.Multiply, Subtract(loop.Variable, loop.From), subscript.Step));
        }

        var apart = ToLinear(subscript.First, at).Subtract(ToLinear(loop.From, at));
        if (!apart.IsConstant)
        {
            return Add(Subtract(loop.Variable, loop.From), subscript.First);
        }

        var distance = new Expression.Literal(DataType.Integer, Math.Abs(apart.Constant).ToString(CultureInfo.InvariantCulture));
        return apart.Constant switch
        {
            0 => loop.Variable,
            > 0 => Add(loop.Variable, distance),
            _ => Subtract(loop.Variable, distance),
        };
    }

    // Where both are known when translating, a dimension has as many
    // elements as the one it is stored to.
    private void RequireSameExtent(ArrayOperand operand, Subscript subscript, LoopAxis loop, int dimension, SourceLocation at)
    {
        if (subscript.Step is not null || loop.Stored.Step is not null)
        {
            return;
        }

        var here = ToLinear(subscript.Last, at).Subtract(ToLinear(subscript.First, at));
        var stored = ToLinear(loop.Stored.Last, at).Subtract(ToLinear(loop.Stored.First, at));
        var apart = here.Subtract(stored);
        if (apart.IsConstant && apart.Constant != 0)
        {
            var known = here.IsConstant && stored.IsConstant
                ? $"{here.Constant + 1} element(s) where {stored.Constant + 1} are stored to"
                : $"{Math.Abs(apart.Constant)} element(s) {(apart.Constant > 0 ? "more" : "fewer")} than are stored to";
            throw at.Error($"{operand.Symbol.Name} has {known}, in dimension {dimension} of the statement: the shapes do not agree.");
        }
    }

    // The array stored to may stand on the right where no turn of the
    // loops reads an element an earlier turn stored. That is so where a
    // single subscript of the two is known to differ, which keeps them
    // apart; where every dimension that runs is written as the stored
    // one's, the others being single subscripts that are either all the
    // same or keep the two apart; and where one dimension runs, by ones,
    // from no earlier than the stored one does, so that what is read
    // lies at or past what is being stored.
    private bool IsCopyNeeded(ArrayOperand operand, Context context)
    {
        var target = context.Target;
        if (operand.Symbol.Name != target.Symbol.Name)
        {
            // Two arrays that share storage may lie over each other
            // anyhow.
            return _equivalenced.Contains(operand.Symbol.Name) && _equivalenced.Contains(target.Symbol.Name);
        }

        var pairs = operand.Subscripts.Zip(target.Subscripts).ToList();
        var isAlike = pairs.TrueForAll(pair => pair.First.IsAxis == pair.Second.IsAxis);
        var isApart = pairs.Exists(pair => !pair.First.IsAxis && !pair.Second.IsAxis
            && ToLinear(pair.First.First, context.At).Subtract(ToLinear(pair.Second.First, context.At)) is { IsConstant: true, Constant: not 0 });
        var isSame = isAlike && pairs.TrueForAll(pair => !pair.First.IsAxis
            || (IsWrittenAlike(pair.First.First, pair.Second.First) && IsWrittenAlike(pair.First.Step, pair.Second.Step)));
        var running = pairs.Where(pair => pair.First.IsAxis).ToList();
        var isAhead = isAlike && running is [{ First.Step: null, Second.Step: null } only]
            && ToLinear(only.First.First, context.At).Subtract(ToLinear(only.Second.First, context.At)) is { IsConstant: true, Constant: >= 0 };
        return !isApart && !isSame && !isAhead;
    }

    private static bool IsWrittenAlike(Expression? left, Expression? right) =>
        (left is null && right is null) || (left is not null && right is not null && ExpressionKey.Of(left) == ExpressionKey.Of(right));

    private LinearForm ToLinear(Expression expression, SourceLocation at) => LinearForm.Make(expression, _constants, at.Line);

    // An array's subscripts with each made plainly the same at every
    // turn.
    private ArrayOperand Stabilize(ArrayOperand operand, List<Statement> prelude, ArrayOperand? target, SourceLocation at) =>
        operand with
        {
            Subscripts =
            [
                .. operand.Subscripts.Select(subscript =>
                {
                    var first = Stabilize(subscript.First, prelude, target, at);
                    return subscript with
                    {
                        First = first,
                        Last = subscript.IsAxis ? Stabilize(subscript.Last, prelude, target, at) : first,
                        Step = subscript.Step is null ? null : Stabilize(subscript.Step, prelude, target, at),
                    };
                }),
            ],
        };

    // A single value read into a variable before the loops, unless it is
    // plainly the same at every turn.
    private Expression Stabilize(Expression expression, List<Statement> prelude, ArrayOperand? target, SourceLocation at)
    {
        if (IsStable(expression))
        {
            return expression;
        }

        var type = _typer.ResolveType(expression, at);
        if (type == DataType.Character)
        {
            // Text has a length a variable made here would have to be
            // given. It is left where it stands, which is right as long
            // as no turn of the loops can change it.
            var names = NameWalker.NamesIn(expression).ToList();
            return target is not null && names.Contains(target.Symbol.Name)
                ? throw at.Error($"Text read from {target.Symbol.Name}, which the statement stores to, is not handled yet.")
                : expression;
        }

        var name = MakeName("T", type);
        prelude.Add(new Statement.Assignment(new Expression.Name(name), expression));
        return new Expression.Name(name);
    }

    // A name no name of the unit is, for a variable of a type.
    private string MakeName(string prefix, DataType type, bool isTemporary = false)
    {
        for (var number = _made.Count + 1; ; number++)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"{prefix}_{number}");
            if (_table.Find(name) is null && _made.TrueForAll(made => made.Name != name))
            {
                _made.Add((name, type, isTemporary));
                return name;
            }
        }
    }

    // The variables made are declared before the first statement that
    // does something.
    private List<Construct> DeclareMade(List<Construct> body)
    {
        var first = body.FindIndex(construct => construct is not Construct.Simple { Statement: var parsed } || !IsSpecification(parsed));
        var source = ToPlain(body[first] switch
        {
            Construct.Simple simple => simple.Statement.Source,
            Construct.If block => block.Branches[0].Header.Source,
            Construct.Loop loop => loop.Header.Source,
            _ => _table.Unit.End.Source,
        });
        var declarations = _made
            .GroupBy(made => made.Type)
            .Select(Construct (group) => new Construct.Simple(new ParsedStatement(
                new Statement.TypeDeclaration(
                    new TypeSpecification(group.Key, null),
                    [.. group.Select(made => new DeclaredEntity(made.Name, made.IsTemporary ? [new DimensionBound(null, null)] : [], null))]),
                source)));
        body.InsertRange(first, declarations);
        return body;
    }

    private bool IsSpecification(ParsedStatement parsed) => parsed.Statement
        is Statement.TypeDeclaration or Statement.Dimension or Statement.Parameter or Statement.ImplicitNone or Statement.Implicit
        or Statement.Save or Statement.Common or Statement.External or Statement.Intrinsic or Statement.Include or Statement.Data
        or Statement.Equivalence or Statement.FormatSpecification
        || _table.StatementFunctions.Contains(parsed);

    private bool IsIntrinsic(string name) =>
        Intrinsics.Contains(name) && _table.Find(name) is null or { IsArray: false, IsExternal: false, IsStatementFunction: false, IsDummyArgument: false };

    private bool IsArray(Expression expression) => expression switch
    {
        Expression.Name name => _table.Find(name.Identifier) is { IsArray: true, Kind: SymbolKind.Variable },
        Expression.Substring { Target: Expression.Name name } => _table.Find(name.Identifier) is { IsArray: true },
        Expression.Reference reference => _table.Find(reference.Identifier) is { IsArray: true } && reference.Arguments.Any(argument => argument is Expression.Range),
        _ => false,
    };

    // Whether an expression has an array or a section in it that makes
    // it one value for each turn of the loops. A whole array given to a
    // function of the program's is passed as FORTRAN 77 passes one, and
    // is not such; nor is one given to a function that asks about its
    // argument, its length or its type, and gives one answer.
    private bool HasArray(Expression? expression) => expression switch
    {
        null or Expression.Literal or Expression.ComplexLiteral => false,
        Expression.Range or Expression.ArrayConstructor => true,
        _ when IsArray(expression) || IsTransfer(expression) => true,
        Expression.Name => false,
        Expression.Unary unary => HasArray(unary.Operand),
        Expression.Binary binary => HasArray(binary.Left) || HasArray(binary.Right),
        Expression.Parenthesized parenthesized => HasArray(parenthesized.Inner),
        Expression.Substring substring => HasArray(substring.Target) || HasArray(substring.First) || HasArray(substring.Last),
        Expression.Reference reference when IsIntrinsic(reference.Identifier) && (reference.Identifier == "LEN" || NumericInquiry.Contains(reference.Identifier)) => false,
        Expression.Reference reference when IsIntrinsic(reference.Identifier) || _table.Find(reference.Identifier) is { IsArray: true } =>
            reference.Arguments.Any(HasArray),
        Expression.Reference reference => reference.Arguments.Any(argument => argument is not Expression.Name && HasArray(argument)),
        _ => false,
    };

    // An array as it stands in a statement over arrays: every dimension
    // either runs, from a first subscript to a last, or has one
    // subscript. A whole array runs in all of them, over its bounds.
    private ArrayOperand? GetOperand(Expression expression, SourceLocation at)
    {
        if (!IsArray(expression))
        {
            return null;
        }

        var (name, written) = expression switch
        {
            Expression.Name whole => (whole.Identifier, (IReadOnlyList<Expression>?)null),
            Expression.Substring { Target: Expression.Name of } range => (of.Identifier, [new Expression.Range(range.First, range.Last, null)]),
            Expression.Reference reference => (reference.Identifier, reference.Arguments),
            _ => throw new ArgumentOutOfRangeException(nameof(expression)),
        };
        var symbol = _table.Find(name) ?? throw new ArgumentOutOfRangeException(nameof(expression));
        if (written is not null && written.Count != symbol.Dimensions.Count)
        {
            throw at.Error($"{name} has {symbol.Dimensions.Count} dimension(s), and {written.Count} subscript(s) are written.");
        }

        var subscripts = new List<Subscript>();
        for (var index = 0; index < symbol.Dimensions.Count; index++)
        {
            var bound = symbol.Dimensions[index];
            switch (written?[index])
            {
                case null:
                    subscripts.Add(new Subscript(
                        bound.Lower ?? One,
                        bound.Upper ?? throw at.Error($"{symbol.Name} has no upper bound in its last dimension, so the whole of it is not known and cannot stand in a statement over arrays."),
                        null,
                        IsAxis: true));
                    break;
                case Expression.Range range:
                    subscripts.Add(new Subscript(range.First ?? bound.Lower ?? One, range.Last ?? RequireUpper(symbol, bound, at), range.Step, IsAxis: true));
                    break;
                case var single:
                    subscripts.Add(new Subscript(single, single, null, IsAxis: false));
                    break;
            }
        }

        return new ArrayOperand(symbol, subscripts);
    }

    private static Expression RequireUpper(Symbol symbol, DimensionBound bound, SourceLocation at) =>
        bound.Upper ?? throw at.Error($"{symbol.Name} has no upper bound in its last dimension, so a section of it has to say where it ends.");

    // One dimension of an array in a statement: where it runs from and
    // to and by how much, or its one subscript, which is then both.
    private sealed record Subscript(Expression First, Expression Last, Expression? Step, bool IsAxis);

    private sealed record ArrayOperand(Symbol Symbol, IReadOnlyList<Subscript> Subscripts);

    // The loop of one dimension of what is stored to: its variable, what
    // it runs from and to, and the dimension. One that is counted runs
    // from nothing, and a subscript is its first and so many steps.
    private sealed record LoopAxis(Expression.Name Variable, Subscript Stored, Expression From, Expression To)
    {
        public bool IsCounted { get; init; }
    }

    private sealed record Context(ArrayOperand Target, IReadOnlyList<LoopAxis> Loops, List<Statement> Prelude, SourceLocation At)
    {
        // Whether a turn of the loops may read what an earlier turn
        // stored, so that the values are to be worked out first.
        public bool NeedsCopy { get; set; }

        // The temporary arrays taken for the statement, in the order
        // they were taken.
        public List<string> Temporaries { get; } = [];
    }
}
