namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Gives a statement or an expression again with some of its expressions
/// replaced, and everything else as it was: what a step that rewrites the
/// parsed program stands on, so that it need not know every statement.
/// </summary>
internal static class SyntaxRewriter
{
    /// <summary>
    /// Gives the statements of a unit, or of a block of it, with each
    /// replaced by what a function makes of it: those that open and close
    /// a block as well as those in it.
    /// </summary>
    /// <param name="body">The statements, with their blocks.</param>
    /// <param name="rewrite">What is asked for each statement, which gives the statement to stand there.</param>
    public static List<Construct> Rewrite(IReadOnlyList<Construct> body, Func<ParsedStatement, ParsedStatement> rewrite) =>
    [
        .. body.Select(Construct (construct) => construct switch
        {
            Construct.Simple simple => simple with { Statement = rewrite(simple.Statement) },
            Construct.If block => block with
            {
                Branches = [.. block.Branches.Select(branch => new IfBranch(rewrite(branch.Header), Rewrite(branch.Body, rewrite)))],
                End = rewrite(block.End),
            },
            Construct.Loop loop => RewriteLoop(loop, rewrite),
            _ => construct,
        }),
    ];

    /// <summary>Gives a statement with each expression it holds replaced by what a function makes of it.</summary>
    /// <param name="statement">The statement.</param>
    /// <param name="rewrite">What is asked for each expression the statement holds directly, which gives the expression to stand there.</param>
    public static Statement Rewrite(Statement statement, Func<Expression, Expression> rewrite)
    {
        Expression? Optional(Expression? expression) => expression is null ? null : rewrite(expression);
        IReadOnlyList<Expression> All(IReadOnlyList<Expression> expressions) => [.. expressions.Select(rewrite)];
        IReadOnlyList<IOControl> Controls(IReadOnlyList<IOControl> controls) => [.. controls.Select(control => control with { Value = Optional(control.Value) })];
        IReadOnlyList<IOItem> Items(IReadOnlyList<IOItem> items) =>
        [
            .. items.Select(IOItem (item) => item switch
            {
                IOItem.Value value => value with { Expression = rewrite(value.Expression) },
                IOItem.ImpliedDo loop => loop with { Items = Items(loop.Items), First = rewrite(loop.First), Last = rewrite(loop.Last), Step = Optional(loop.Step) },
                _ => item,
            }),
        ];

        LengthSpecification? Length(LengthSpecification? length) => length is { Value: { } value } ? length with { Value = rewrite(value) } : length;
        IReadOnlyList<DeclaredEntity> Entities(IReadOnlyList<DeclaredEntity> entities) =>
        [
            .. entities.Select(entity => entity with
            {
                Dimensions = [.. entity.Dimensions.Select(bound => new DimensionBound(Optional(bound.Lower), Optional(bound.Upper)))],
                Length = Length(entity.Length),
            }),
        ];
        IReadOnlyList<NamedConstant> Constants(IReadOnlyList<NamedConstant> constants) =>
            [.. constants.Select(constant => constant with { Value = rewrite(constant.Value) })];

        return statement switch
        {
            Statement.TypeDeclaration declaration => declaration with
            {
                Type = declaration.Type with { Length = Length(declaration.Type.Length) },
                Entities = Entities(declaration.Entities),
                Constants = Constants(declaration.Constants),
            },
            Statement.Dimension dimension => dimension with { Entities = Entities(dimension.Entities) },
            Statement.Parameter parameter => parameter with { Constants = Constants(parameter.Constants) },
            Statement.Assignment assignment => assignment with { Target = rewrite(assignment.Target), Value = rewrite(assignment.Value) },
            Statement.Call call => call with { Arguments = All(call.Arguments) },
            Statement.BlockIf block => block with { Condition = rewrite(block.Condition) },
            Statement.ElseIf block => block with { Condition = rewrite(block.Condition) },
            Statement.LogicalIf logical => logical with { Condition = rewrite(logical.Condition), Body = Rewrite(logical.Body, rewrite) },
            Statement.ComputedGoTo jump => jump with { Selector = rewrite(jump.Selector) },
            Statement.ArithmeticIf test => test with { Value = rewrite(test.Value) },
            Statement.Return { Alternate: { } alternate } leave => leave with { Alternate = rewrite(alternate) },
            Statement.Do loop => loop with { First = rewrite(loop.First), Last = rewrite(loop.Last), Step = Optional(loop.Step) },
            Statement.DoWhile loop => loop with { Condition = rewrite(loop.Condition) },
            Statement.SelectCase select => select with { Selector = rewrite(select.Selector) },
            Statement.Case chosen => chosen with { Ranges = [.. chosen.Ranges.Select(range => range with { Low = Optional(range.Low), High = Optional(range.High) })] },
            Statement.TakeTemporary take => take with { Count = rewrite(take.Count) },
            Statement.TransferStorage transfer => transfer with
            {
                Target = rewrite(transfer.Target),
                TargetCount = rewrite(transfer.TargetCount),
                Source = rewrite(transfer.Source),
                SourceCount = rewrite(transfer.SourceCount),
            },
            Statement.Read read => read with { Controls = Controls(read.Controls), Items = Items(read.Items) },
            Statement.Write write => write with { Controls = Controls(write.Controls), Items = Items(write.Items) },
            Statement.Print print => print with { Format = Optional(print.Format), Items = Items(print.Items) },
            Statement.Open open => open with { Controls = Controls(open.Controls) },
            Statement.Close close => close with { Controls = Controls(close.Controls) },
            Statement.Inquire inquire => inquire with { Controls = Controls(inquire.Controls) },
            Statement.Rewind rewind => rewind with { Controls = Controls(rewind.Controls) },
            Statement.Backspace backspace => backspace with { Controls = Controls(backspace.Controls) },
            Statement.EndFile endFile => endFile with { Controls = Controls(endFile.Controls) },
            _ => statement,
        };
    }

    // A loop that ends at a labelled statement has that statement as its
    // last and as its end, and the two are to stay one.
    private static Construct.Loop RewriteLoop(Construct.Loop loop, Func<ParsedStatement, ParsedStatement> rewrite)
    {
        var body = Rewrite(loop.Body, rewrite);
        return loop with
        {
            Header = rewrite(loop.Header),
            Body = body,
            End = loop.EndsAtLabel && body is [.., Construct.Simple last] ? last.Statement : loop.End,
        };
    }

    /// <summary>
    /// Gives an expression with some of its parts replaced. Each part is
    /// asked about from the whole inwards, and one that is replaced is not
    /// looked into.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="replace">What is asked for each part, which gives what stands in its place, or nothing to keep it and look into it.</param>
    public static Expression Rewrite(Expression expression, Func<Expression, Expression?> replace)
    {
        if (replace(expression) is { } replaced)
        {
            return replaced;
        }

        Expression? Optional(Expression? part) => part is null ? null : Rewrite(part, replace);
        return expression switch
        {
            Expression.Reference reference => reference with { Arguments = [.. reference.Arguments.Select(argument => Rewrite(argument, replace))] },
            Expression.Substring substring => substring with { Target = Rewrite(substring.Target, replace), First = Optional(substring.First), Last = Optional(substring.Last) },
            Expression.Range range => range with { First = Optional(range.First), Last = Optional(range.Last), Step = Optional(range.Step) },
            Expression.ArrayConstructor constructor => constructor with { Items = [.. constructor.Items.Select(item => Rewrite(item, replace))] },
            Expression.ComplexLiteral complex => complex with { Real = Rewrite(complex.Real, replace), Imaginary = Rewrite(complex.Imaginary, replace) },
            Expression.NamedArgument named => named with { Value = Rewrite(named.Value, replace) },
            Expression.Unary unary => unary with { Operand = Rewrite(unary.Operand, replace) },
            Expression.Binary binary => binary with { Left = Rewrite(binary.Left, replace), Right = Rewrite(binary.Right, replace) },
            Expression.Parenthesized parenthesized => parenthesized with { Inner = Rewrite(parenthesized.Inner, replace) },
            _ => expression,
        };
    }
}
