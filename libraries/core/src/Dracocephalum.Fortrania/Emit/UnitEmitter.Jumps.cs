using System.Globalization;
using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Emit;

/// <content>
/// Statement labels and the jumps to them. FORTRAN 77 lets control go to a
/// statement of the block the jump is in or of one that encloses it, and
/// never into a block from outside (ANSI X3.9-1978, 11.6.1.2 and 11.10.8),
/// which is the rule C# has for <c>goto</c> and a label. So a jump is
/// written as a jump and a label as a label, each where the FORTRAN has it.
/// </content>
internal sealed partial class UnitEmitter
{
    // The loops being written, innermost last: an EXIT or a CYCLE belongs
    // to the innermost.
    private readonly Stack<LoopJumps> _loopsOpen = new();

    // The bodies around the statement being written, outermost first: the
    // statements of the method, then the body of each block and loop that
    // is open. A list here is the very list the unit's tree holds.
    private readonly List<IReadOnlyList<Construct>> _enclosing = [];

    // Where each label of the method being written stands, and which of
    // them something jumps to. A label nothing jumps to is not written:
    // C# warns of one, and most labels of a program only end a loop.
    private Dictionary<int, LabelPlace> _labels = [];

    // How many loops have been written, which numbers their labels.
    private int _loopJumps;

    // The FORMAT statements of the unit, each format by its label.
    private Dictionary<int, string> _formats = [];
    private HashSet<int> _jumpedTo = [];

    // The labels the method's ASSIGN statements give each variable, and
    // the variables an assigned GO TO goes by without saying which labels
    // they may hold: such a one may go to any label its variable is given.
    private Dictionary<string, SortedSet<int>> _assigned = new(StringComparer.Ordinal);
    private HashSet<string> _followed = new(StringComparer.Ordinal);
    private bool? _returnsAlternate;

    // What a label is called in the translation. No FORTRAN name is
    // spelled so: a variable's is in lower case.
    private static string GetLabelName(int label) => string.Create(CultureInfo.InvariantCulture, $"L{label}");

    // Reads the labels of a method's statements before any is written, since
    // a jump may go forward.
    private void FindLabels(IReadOnlyList<Construct> statements)
    {
        _labels = [];
        _jumpedTo = [];
        _assigned = new(StringComparer.Ordinal);
        _followed = new(StringComparer.Ordinal);
        _formats = [];
        FindLabels(statements, [statements]);
        foreach (var variable in _followed)
        {
            _jumpedTo.UnionWith(GetAssigned(variable));
        }
    }

    private SortedSet<int> GetAssigned(string variable) => _assigned.TryGetValue(variable, out var labels) ? labels : [];

    private void FindLabels(IReadOnlyList<Construct> body, IReadOnlyList<IReadOnlyList<Construct>> enclosing)
    {
        foreach (var construct in body)
        {
            switch (construct)
            {
                case Construct.Simple { Statement: { Statement: Statement.FormatSpecification format, Source.Label: { } label } }:
                    _formats[label] = format.Text;
                    break;

                case Construct.Simple simple:
                    Place(simple.Statement, enclosing, canBeJumpedTo: IsExecutable(simple.Statement.Statement));
                    NoteJumps(simple.Statement.Statement);
                    break;

                case Construct.If block:
                    for (var index = 0; index < block.Branches.Count; index++)
                    {
                        // Only the IF itself can be jumped to. An ELSE or an
                        // ELSE IF cannot, from anywhere (11.6.1.2).
                        Place(block.Branches[index].Header, enclosing, canBeJumpedTo: index == 0);
                        FindLabels(block.Branches[index].Body, [.. enclosing, block.Branches[index].Body]);
                    }

                    // An END IF does nothing, so a jump to it from inside
                    // the block is a jump to what follows the block.
                    Place(block.End, enclosing, canBeJumpedTo: true);
                    break;

                case Construct.Loop loop:
                    Place(loop.Header, enclosing, canBeJumpedTo: true);
                    FindLabels(loop.Body, [.. enclosing, loop.Body]);
                    if (!loop.EndsAtLabel)
                    {
                        // A jump to an END DO goes on to the next turn.
                        Place(loop.End, [.. enclosing, loop.Body], canBeJumpedTo: true);
                    }

                    break;
            }
        }
    }

    private void Place(ParsedStatement statement, IReadOnlyList<IReadOnlyList<Construct>> enclosing, bool canBeJumpedTo)
    {
        if (statement.Source.Label is not { } label)
        {
            return;
        }

        if (!_labels.TryAdd(label, new LabelPlace(statement.Source.Line, enclosing, canBeJumpedTo)))
        {
            throw new FortranAnalysisException(
                statement.Source.Line,
                null,
                string.Create(CultureInfo.InvariantCulture, $"The label {label} is on line {_labels[label].Line} already."));
        }
    }

    private void NoteJumps(Statement statement)
    {
        switch (statement)
        {
            case Statement.GoTo jump:
                _jumpedTo.Add(jump.Label);
                break;
            case Statement.ComputedGoTo jump:
                _jumpedTo.UnionWith(jump.Labels);
                break;
            case Statement.ArithmeticIf test:
                _jumpedTo.UnionWith([test.Negative, test.Zero, test.Positive]);
                break;
            case Statement.Call call:
                _jumpedTo.UnionWith(call.ReturnLabels);
                break;
            case Statement.AssignLabel assign:
                if (!_assigned.TryGetValue(assign.Variable, out var given))
                {
                    _assigned[assign.Variable] = given = [];
                }

                given.Add(assign.Label);
                break;
            case Statement.AssignedGoTo { Labels.Count: 0 } jump:
                _followed.Add(jump.Variable);
                break;
            case Statement.AssignedGoTo jump:
                _jumpedTo.UnionWith(jump.Labels);
                break;
            case Statement.Read { Controls: var controls }:
                NoteJumps(controls);
                break;
            case Statement.Write { Controls: var controls }:
                NoteJumps(controls);
                break;
            case Statement.Open { Controls: var controls }:
                NoteJumps(controls);
                break;
            case Statement.Close { Controls: var controls }:
                NoteJumps(controls);
                break;
            case Statement.Inquire { Controls: var controls }:
                NoteJumps(controls);
                break;
            case Statement.Rewind { Controls: var controls }:
                NoteJumps(controls);
                break;
            case Statement.Backspace { Controls: var controls }:
                NoteJumps(controls);
                break;
            case Statement.LogicalIf guarded:
                NoteJumps(guarded.Body);
                break;
        }
    }

    // The labels the ERR= and END= of a statement of input or output name.
    private void NoteJumps(IReadOnlyList<IOControl> controls)
    {
        foreach (var control in controls)
        {
            if (control is { Keyword: "ERR" or "END", Value: Expression.Literal { Type: DataType.Integer } label })
            {
                _jumpedTo.Add(int.Parse(label.Text, CultureInfo.InvariantCulture));
            }
        }
    }

    // The label of a statement, before the statement, where something jumps
    // to it.
    private void WriteLabel(ParsedStatement statement)
    {
        if (statement.Source.Label is { } label && _jumpedTo.Contains(label))
        {
            _body.Add(new TreeStatement.Label(GetLabelName(label)));
        }
    }

    private TreeStatement.GoTo Jump(int label)
    {
        if (!_labels.TryGetValue(label, out var place))
        {
            // The statements of another entry point are another method's.
            throw _table.EntryPoints.Count > 1
                ? Unsupported(string.Create(CultureInfo.InvariantCulture, $"a GO TO whose label, {label}, is not among the statements of its own entry point"))
                : Fault($"GO TO {label}: no statement of the program unit has that label.");
        }

        if (!place.CanBeJumpedTo)
        {
            throw Fault($"GO TO {label}: the statement on line {place.Line} cannot be jumped to.");
        }

        // The label is in reach where every body around it is around the
        // jump as well.
        var isInReach = place.Enclosing.Count <= _enclosing.Count
            && place.Enclosing.Select((body, depth) => ReferenceEquals(body, _enclosing[depth])).All(isSame => isSame);
        if (!isInReach)
        {
            throw Unsupported(string.Create(
                CultureInfo.InvariantCulture,
                $"a GO TO into a block or a loop from outside it, to the label {label} on line {place.Line},"));
        }

        return new TreeStatement.GoTo(GetLabelName(label));
    }

    // A computed GO TO goes to the label its selector counts to, from one,
    // and on to the next statement where it counts to none (11.2). The
    // selector is worked out once and tested against each place in turn:
    // the lists are short, and a chain of tests is made of what every pass
    // over the tree already knows.
    private void WriteComputedJump(Statement.ComputedGoTo jump)
    {
        var selector = new TreeExpression.Local(string.Create(CultureInfo.InvariantCulture, $"_selector{++_tests}"));
        _body.Add(new TreeStatement.Declare("int", selector.Name, Value(jump.Selector).Node));
        _body.Add(new TreeStatement.If(
        [
            .. jump.Labels.Select((label, index) => new TreeStatement.Branch(
                new TreeExpression.Binary(TreeExpression.Operation.Equal, selector, new TreeExpression.Integer(index + 1)),
                [Jump(label)])),
        ]));
    }

    // An arithmetic IF goes to its first label for a value below zero, to
    // its second for zero and to its third for one above (11.4). The value
    // is worked out once. Where two of the labels are one, one test is
    // enough; a value that is no number is below nothing and equal to
    // nothing, and goes where the third label says, as it does in the
    // reference compiler's program.
    private void WriteArithmeticIf(Statement.ArithmeticIf test)
    {
        var value = Value(test.Value);
        var sign = new TreeExpression.Local(string.Create(CultureInfo.InvariantCulture, $"_sign{++_tests}"));
        _body.Add(new TreeStatement.Declare(ValueType(value.Type), sign.Name, value.Node));

        TreeExpression Compare(TreeExpression.Operation operation) => new TreeExpression.Binary(operation, sign, Zero);
        TreeStatement.Branch To(TreeExpression? condition, int label) => new(condition, [Jump(label)]);

        IReadOnlyList<TreeStatement.Branch> branches = (test.Negative == test.Zero, test.Zero == test.Positive) switch
        {
            (true, _) => [To(Compare(TreeExpression.Operation.LessOrEqual), test.Negative), To(null, test.Positive)],
            (_, true) => [To(Compare(TreeExpression.Operation.Less), test.Negative), To(null, test.Positive)],
            _ when test.Negative == test.Positive => [To(Compare(TreeExpression.Operation.Equal), test.Zero), To(null, test.Positive)],
            _ => [To(Compare(TreeExpression.Operation.Less), test.Negative), To(Compare(TreeExpression.Operation.Equal), test.Zero), To(null, test.Positive)],
        };
        _body.Add(new TreeStatement.If(branches));
    }

    // ASSIGN gives its variable the number of the label, which is what the
    // variable is then compared with. The language says only that the
    // variable holds no number a program may use (10.3), so any number
    // that tells the labels apart serves, and the label's own reads best
    // beside the source.
    private void WriteAssignedLabel(Statement.AssignLabel assign)
    {
        if (!_labels.ContainsKey(assign.Label) && !_formats.ContainsKey(assign.Label))
        {
            throw Fault($"ASSIGN {assign.Label} TO {assign.Variable}: no statement of the program unit has that label.");
        }

        _body.Add(new TreeStatement.Assign(Target(new Expression.Name(assign.Variable)).Node, new TreeExpression.Integer(assign.Label)));
    }

    // An assigned GO TO goes to the label its variable holds (11.3): the
    // variable is tested against each label it may hold, those the
    // statement lists or, where it lists none, every one an ASSIGN of the
    // method gives it. The language has the variable hold one of them, so a
    // program that keeps to it never goes on past the tests.
    private void WriteAssignedJump(Statement.AssignedGoTo jump)
    {
        IReadOnlyList<int> labels = jump.Labels.Count > 0 ? [.. jump.Labels.Distinct()] : [.. GetAssigned(jump.Variable)];
        if (labels.Count == 0)
        {
            throw Fault($"GO TO {jump.Variable}: no ASSIGN of the program unit gives {jump.Variable} a label.");
        }

        var variable = Value(new Expression.Name(jump.Variable)).Node;
        _body.Add(new TreeStatement.If(
        [
            .. labels.Select(label => new TreeStatement.Branch(
                new TreeExpression.Binary(TreeExpression.Operation.Equal, variable, new TreeExpression.Integer(label)),
                [Jump(label)])),
        ]));
    }

    // Whether the unit's subroutine gives back, as a number, which of its
    // alternate returns it leaves by: one of its headings has an asterisk
    // among its dummy arguments, or one of its statements is a RETURN with
    // an expression. Every method of such a unit gives the number back, an
    // entry that takes no label too, since they are one body of statements.
    private bool ReturnsAlternate => _returnsAlternate ??=
        _table.EntryPoints.Any(entry => entry.Statement.AlternateReturns() > 0) || HasAlternateReturn(_table.Unit.Body);

    private static bool HasAlternateReturn(IReadOnlyList<Construct> body) => body.Any(construct => construct switch
    {
        Construct.Simple { Statement.Statement: Statement.Return { Alternate: not null } } => true,
        Construct.Simple { Statement.Statement: Statement.LogicalIf { Body: Statement.Return { Alternate: not null } } } => true,
        Construct.If block => block.Branches.Any(branch => HasAlternateReturn(branch.Body)),
        Construct.Loop loop => HasAlternateReturn(loop.Body),
        _ => false,
    });

    // A subroutine with alternate returns gives back a number: zero for a
    // plain RETURN and for running off its end, and for RETURN with an
    // expression the expression's value, which the caller reads (15.8.3).
    // A value that counts to none of the caller's labels is a plain
    // return there, as the language has it.
    private TreeStatement.Return MakeReturn(Statement.Return returning)
    {
        if (!ReturnsAlternate)
        {
            return new TreeStatement.Return(null);
        }

        return new TreeStatement.Return(returning.Alternate is { } alternate ? Value(alternate).Node : Zero);
    }

    // A call that gives labels for alternate returns: the subroutine says
    // by which of them it came back, counting from one, and anything else
    // goes on to the next statement.
    private void WriteCallWithReturnLabels(Statement.Call call)
    {
        if (_table.Find(call.Name) is { IsDummyArgument: true })
        {
            throw Unsupported("a call with alternate returns of a procedure that is a dummy argument");
        }

        if (FindAnywhere(call.Name) is not { } callee)
        {
            throw Unsupported("a call with alternate returns of a subroutine the program does not define");
        }

        if (callee.AlternateReturns != call.ReturnLabels.Count)
        {
            throw Fault($"{call.Name} takes {callee.AlternateReturns} alternate returns and is given {call.ReturnLabels.Count} labels.");
        }

        var back = new TreeExpression.Local(string.Create(CultureInfo.InvariantCulture, $"_return{++_tests}"));
        _body.Add(new TreeStatement.Declare("int", back.Name, InvocationNode(call.Name, call.Arguments)));
        _body.Add(new TreeStatement.If(
        [
            .. call.ReturnLabels.Select((label, index) => new TreeStatement.Branch(
                new TreeExpression.Binary(TreeExpression.Operation.Equal, back, new TreeExpression.Integer(index + 1)),
                [Jump(label)])),
        ]));
    }

    private FortranAnalysisException Fault(FormattableString message) =>
        new(_line, null, message.ToString(CultureInfo.InvariantCulture));

    // Where a label stands: its line, the bodies around its statement,
    // outermost first, and whether control may go there at all.
    private sealed record LabelPlace(int Line, IReadOnlyList<IReadOnlyList<Construct>> Enclosing, bool CanBeJumpedTo);

    // A loop being written: the labels an EXIT and a CYCLE in it jump to,
    // and whether it has either, since a label nothing jumps to is not
    // written.
    private sealed class LoopJumps(int number)
    {
        public string ExitLabel { get; } = string.Create(CultureInfo.InvariantCulture, $"_exit{number}");

        public string CycleLabel { get; } = string.Create(CultureInfo.InvariantCulture, $"_cycle{number}");

        public bool Exits { get; set; }

        public bool Cycles { get; set; }
    }
}
