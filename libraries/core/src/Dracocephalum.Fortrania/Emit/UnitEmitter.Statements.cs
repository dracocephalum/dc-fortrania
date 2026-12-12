using System.Globalization;
using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Emit;

/// <content>Turns statements, blocks and loops into the program tree.</content>
internal sealed partial class UnitEmitter
{
    private void Write(IReadOnlyList<Construct> body, Symbol? result)
    {
        _enclosing.Add(body);
        foreach (var construct in body)
        {
            Write(construct, result);
        }

        _enclosing.RemoveAt(_enclosing.Count - 1);
    }

    private void Write(Construct construct, Symbol? result)
    {
        switch (construct)
        {
            case Construct.Simple simple:
                _line = simple.Statement.Source.Line;
                WriteComments(simple.Statement, IsExecutable(simple.Statement.Statement));
                WriteLabel(simple.Statement);
                Write(simple.Statement.Statement, result);
                break;

            // The comments before an ELSE or ELSE IF are about the arm it
            // opens, and go inside it; those before the END IF or END DO
            // close the block they are in.
            case Construct.If block:
                var branches = new List<TreeStatement.Branch>();
                for (var index = 0; index < block.Branches.Count; index++)
                {
                    var branch = block.Branches[index];
                    _line = branch.Header.Source.Line;
                    ReleaseSlots();
                    if (index == 0)
                    {
                        WriteComments(branch.Header, isExecutable: true);
                        WriteLabel(branch.Header);
                    }

                    var condition = branch.Header.Statement switch
                    {
                        Statement.BlockIf first => Condition(first.Condition),
                        Statement.ElseIf next => Condition(next.Condition),
                        _ => null,
                    };
                    _body.Begin();
                    if (index > 0)
                    {
                        WriteComments(_body, GetComments(branch.Header));
                    }

                    Write(branch.Body, result);
                    if (index == block.Branches.Count - 1)
                    {
                        WriteComments(_body, WithoutTrailingBlanks(GetComments(block.End)));
                    }

                    branches.Add(new TreeStatement.Branch(condition, _body.End()));
                }

                _body.Add(new TreeStatement.If(branches));
                WriteLabel(block.End);
                break;

            case Construct.Loop loop:
                _line = loop.Header.Source.Line;
                ReleaseSlots();
                WriteComments(loop.Header, isExecutable: true);
                WriteLabel(loop.Header);
                Func<IReadOnlyList<TreeStatement>, TreeStatement> looped = loop.Header.Statement switch
                {
                    Statement.Do counted => CountedLoop(counted),
                    Statement.DoWhile conditional => While(Condition(conditional.Condition)),
                    _ => throw new ArgumentOutOfRangeException(nameof(construct)),
                };
                var leaving = new LoopJumps(++_loopJumps);
                _loopsOpen.Push(leaving);
                _body.Begin();
                Write(loop.Body, result);

                // The statement a loop ends at is the last of its body and
                // was written there, its comments with it.
                if (!loop.EndsAtLabel)
                {
                    WriteComments(_body, WithoutTrailingBlanks(GetComments(loop.End)));
                    WriteLabel(loop.End);
                }

                // A CYCLE goes to the end of the body, from where the loop
                // steps on, and an EXIT to what follows the loop. Each is
                // a jump to a label, as every other jump is written.
                _loopsOpen.Pop();
                if (leaving.Cycles)
                {
                    _body.Add(new TreeStatement.Label(leaving.CycleLabel));
                }

                _body.Add(looped(_body.End()));
                if (leaving.Exits)
                {
                    _body.Add(new TreeStatement.Label(leaving.ExitLabel));
                }

                break;
        }

        static Func<IReadOnlyList<TreeStatement>, TreeStatement> While(TreeExpression condition) =>
            body => new TreeStatement.While(condition, body);
    }

    // Who a statement that ends or pauses the program is of: the library,
    // and the program unit, as a statement on a unit or a file says it.
    private TreeExpression[] FromHere() =>
    [
        new TreeExpression.Local("this"),
        new TreeExpression.Local($"{ProgramUnitsClass}.{_options.Convention.ProcedureName(UnitName)}.{ProgramUnitInstance}"),
    ];

    // A line on unit 0, as WRITE ( 0, '(A)' ) of it would write it.
    private void WriteOnErrorUnit(string line) => WriteInputOutput(new Statement.Write(
        [new IOControl(null, new Expression.Literal(DataType.Integer, "0")), new IOControl(null, new Expression.Literal(DataType.Character, "'(A)'"))],
        [new IOItem.Value(new Expression.Literal(DataType.Character, "'" + line.Replace("'", "''", StringComparison.Ordinal) + "'"))]));

    private void Write(Statement statement, Symbol? result)
    {
        ReleaseSlots();

        switch (statement)
        {
            // The definition of a statement function declares, and is
            // written where a method refers to the function.
            case Statement.Assignment definition when IsStatementFunctionDefinition(definition):
                break;

            case Statement.Assignment assignment:
                var target = Target(assignment.Target);
                if (target.Type == DataType.Character)
                {
                    AssignText(target, assignment);
                    break;
                }

                // A Hollerith constant given to a number is its characters
                // read as that number.
                _body.Add(new TreeStatement.Assign(target.Node, assignment.Value is Expression.Literal { IsHollerith: true } hollerith
                    ? HollerithNode(HollerithValue.GetCharacters(hollerith), target.Type, Root(assignment.Target))
                    : StoredNode(Value(assignment.Value), target.Type)));
                break;

            case Statement.Call { ReturnLabels.Count: > 0 } call:
                WriteCallWithReturnLabels(call);
                break;

            case Statement.Call call:
                _body.Add(new TreeStatement.Evaluate(InvocationNode(call.Name, call.Arguments)));
                break;

            // Memory for a temporary array is a frame of the arena of
            // frames, taken where the statement is and let go of after
            // it: not the stack's, which gives nothing back before the
            // method returns, and the statement may be in a loop.
            case Statement.TakeTemporary take:
                var temporary = _table.Find(take.Name)!;
                var held = new TreeExpression.Local(temporary.Name.ToCSharpLocal());
                var storage = temporary.Type!.Type.ToCSharpStorageType();
                var bytes = new TreeExpression.Product(
                    [new TreeExpression.Converted("long", Group(Value(take.Count).Node)), new TreeExpression.Integer(temporary.Type.Type.GetStorageSize())]);
                _body.Add(new TreeStatement.Declare("var", held.Name + TemporaryMark, new TreeExpression.Call(FrameArena + ".GetMark", [])));
                _body.Add(new TreeStatement.Assign(held, new TreeExpression.Converted(storage + "*", new TreeExpression.Call(FrameArena + ".Take", [bytes]))));
                break;

            case Statement.ReleaseTemporary release:
                _body.Add(new TreeStatement.Evaluate(new TreeExpression.Call(
                    FrameArena + ".Release",
                    [new TreeExpression.Local(_table.Find(release.Name)!.Name.ToCSharpLocal() + TemporaryMark)])));
                break;

            // No more is copied than either side has.
            case Statement.TransferStorage transfer:
                var to = Target(transfer.Target);
                var from = Value(transfer.Source);
                TreeExpression Size(Expression count, DataType type) => new TreeExpression.Product(
                    [new TreeExpression.Converted("long", Group(Value(count).Node)), new TreeExpression.Integer(type.GetStorageSize())]);
                var room = Size(transfer.TargetCount, to.Type);
                _body.Add(new TreeStatement.Evaluate(new TreeExpression.Call(
                    "Buffer.MemoryCopy",
                    [
                        new TreeExpression.AddressOf(from.Node),
                        new TreeExpression.AddressOf(to.Node),
                        room,
                        new TreeExpression.Call("Math.Min", [room, Size(transfer.SourceCount, from.Type)]),
                    ])));
                break;

            case Statement.LogicalIf logical:
                var condition = Condition(logical.Condition);
                _body.Begin();
                Write(logical.Body, result);
                _body.Add(new TreeStatement.If([new TreeStatement.Branch(condition, _body.End())]));
                break;

            case Statement.GoTo jump:
                _body.Add(Jump(jump.Label));
                break;

            case Statement.ComputedGoTo jump:
                WriteComputedJump(jump);
                break;

            case Statement.ArithmeticIf test:
                WriteArithmeticIf(test);
                break;

            case Statement.AssignLabel assign:
                WriteAssignedLabel(assign);
                break;

            case Statement.AssignedGoTo jump:
                WriteAssignedJump(jump);
                break;

            case Statement.Return returning:
                _body.Add(result is null ? MakeReturn(returning) : MakeReturn(result));
                break;

            case Statement.Exit:
                if (!_loopsOpen.TryPeek(out var left))
                {
                    throw Fault($"EXIT is in no DO loop.");
                }

                left.Exits = true;
                _body.Add(new TreeStatement.GoTo(left.ExitLabel));
                break;

            case Statement.Cycle:
                if (!_loopsOpen.TryPeek(out var turned))
                {
                    throw Fault($"CYCLE is in no DO loop.");
                }

                turned.Cycles = true;
                _body.Add(new TreeStatement.GoTo(turned.CycleLabel));
                break;

            // What follows STOP is said on the error unit before the
            // program ends, as the reference compiler says it: digits as
            // the number they are, which is also what the program ends
            // with, and characters as they stand. A STOP by itself says
            // nothing.
            case Statement.Stop stop:
                if (stop.Code is Expression.Literal { Type: DataType.Integer } number)
                {
                    WriteOnErrorUnit("STOP " + int.Parse(number.Text, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                }
                else if (stop.Code is not null)
                {
                    WriteOnErrorUnit("STOP " + (_evaluator.TryEvaluate(stop.Code, _line) is Constant.Character text
                        ? text.Value
                        : throw Unsupported("STOP with anything but digits or a character constant")));
                }

                _body.Add(new TreeStatement.Throw(new TreeExpression.New("FortranStopException", stop.Code switch
                {
                    null => [.. FromHere(), Zero],
                    Expression.Literal { Type: DataType.Integer } code => [.. FromHere(), Value(code).Node],
                    var characters => [.. FromHere(), Zero, new TreeExpression.Utf8(((Constant.Character)_evaluator.TryEvaluate(characters, _line)!).Value)],
                })));
                break;

            // PAUSE once stopped a program until its operator had it go
            // on. The context is told, with what the statement has after
            // the word, and whoever it tells is the operator: the call
            // comes back where the program is to go on.
            case Statement.Pause pause:
                var said = pause.Code switch
                {
                    null => string.Empty,
                    Expression.Literal { Type: DataType.Integer } digits => int.Parse(digits.Text, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
                    var text when _evaluator.TryEvaluate(text, _line) is Constant.Character constant => constant.Value,
                    _ => throw Unsupported("PAUSE with anything but digits or a character constant"),
                };
                _body.Add(new TreeStatement.Evaluate(new TreeExpression.Call("_context.Pause", [.. FromHere(), .. said.Length == 0 ? Array.Empty<TreeExpression>() : [new TreeExpression.Utf8(said)]])));
                break;

            case Statement.Read or Statement.Write or Statement.Print or Statement.Open or Statement.Close
                or Statement.Inquire or Statement.Rewind or Statement.Backspace or Statement.EndFile:
                WriteInputOutput(statement);
                break;

            // What is left declares, and the symbol table has taken it in,
            // or does nothing: CONTINUE, and the END that closes the unit. An
            // ENTRY is where another method starts, and is not met here.
        }
    }

    // Inside a function its name is a variable; what it holds on the way
    // out is the result. A logical one is stored as an integer, and
    // returned as a bool unless the convention has it stay one.
    private TreeStatement.Return MakeReturn(Symbol result)
    {
        TreeExpression name = new TreeExpression.Local(Local(result));
        return new TreeStatement.Return(result.Type!.Type == DataType.Logical && !_options.Convention.ReturnsLogicalAsInteger
            ? new TreeExpression.Binary(TreeExpression.Operation.NotEqual, name, Zero)
            : name);
    }

    private TreeExpression Condition(Expression condition) => Value(condition).Node;

    // A DO loop runs a number of times fixed before it starts, and leaves
    // its variable one step past the last value used. With an integer
    // variable and a step known when translating, a plain comparison against
    // the limit does both. Otherwise the count is worked out first, as the
    // language defines it. What has to be worked out before the loop is
    // added here; the loop itself is given once its body is known.
    private Func<IReadOnlyList<TreeStatement>, TreeStatement> CountedLoop(Statement.Do loop)
    {
        var counter = Target(new Expression.Name(loop.Variable));
        var variable = counter.Node;
        var variableType = counter.Type;
        var first = StoredNode(Value(loop.First), variableType);
        var last = StoredNode(Value(loop.Last), variableType);
        var type = variableType.ToCSharpStorageType();
        var number = (++_loops).ToString(CultureInfo.InvariantCulture);

        var step = loop.Step is null
            ? 1
            : (_evaluator.TryEvaluate(loop.Step, _line) as Constant.Integer)?.Value;

        if (variableType == DataType.Integer && step is { } known && known != 0)
        {
            var limit = last;
            if (_evaluator.TryEvaluate(loop.Last, _line) is null)
            {
                limit = new TreeExpression.Local($"_last{number}");
                _body.Add(new TreeStatement.Declare(type, $"_last{number}", last));
            }

            var comparison = known > 0 ? TreeExpression.Operation.LessOrEqual : TreeExpression.Operation.GreaterOrEqual;
            var advance = new TreeStatement.Advance(variable, new TreeExpression.Integer(Math.Abs((long)known)), IsSubtracted: known < 0);
            return body => new TreeStatement.For(
                new TreeStatement.Assign(variable, first),
                new TreeExpression.Binary(comparison, variable, limit),
                [advance],
                body);
        }

        var increment = loop.Step is null ? One : StoredNode(Value(loop.Step), variableType);
        var stepName = new TreeExpression.Local($"_step{number}");
        var lastName = new TreeExpression.Local($"_last{number}");
        var countName = new TreeExpression.Local($"_count{number}");
        _body.Add(new TreeStatement.Declare(type, stepName.Name, increment));
        _body.Add(new TreeStatement.Declare(type, lastName.Name, last));
        _body.Add(new TreeStatement.Assign(variable, first));

        var span = new TreeExpression.Grouped(Add(Plus(lastName), Minus(variable), Plus(stepName)));
        var count = new TreeExpression.Converted(
            "int",
            new TreeExpression.Grouped(new TreeExpression.Binary(TreeExpression.Operation.Divide, span, stepName)));
        return body => new TreeStatement.For(
            new TreeStatement.Declare("int", countName.Name, count),
            new TreeExpression.Binary(TreeExpression.Operation.Greater, countName, Zero),
            [new TreeStatement.Decrement(countName), new TreeStatement.Advance(variable, stepName)],
            body);
    }
}
