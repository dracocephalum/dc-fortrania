using System.Globalization;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Writes each <c>SELECT CASE</c> of a program unit as the block
/// <c>IF</c> of FORTRAN 77 it stands for: each <c>CASE</c> a branch whose
/// condition says that the value is one of the case's, and <c>CASE
/// DEFAULT</c> the <c>ELSE</c>. It is done once the unit's names are
/// known, since how a value is compared depends on its type, and before
/// anything else looks at the unit.
/// </summary>
/// <remarks>
/// <para>
/// The parser hands a <c>SELECT CASE</c> on as a block <c>IF</c> already,
/// with its own statements as the headers of the branches and an empty
/// branch first. So nothing between the parser and here had to learn a
/// new block.
/// </para>
/// <para>
/// The value is worked out once, as the language has it: into a
/// variable made for it, unless it is plainly the same wherever it
/// stands, a name or a number.
/// </para>
/// </remarks>
internal sealed class SelectCaseLowering
{
    private readonly SymbolTable _table;
    private readonly ExpressionTyper _typer;
    private readonly List<(string Name, DataType Type)> _made = [];

    private SelectCaseLowering(SymbolTable table)
    {
        _table = table;
        _typer = new ExpressionTyper(table);
    }

    /// <summary>Gives a unit with each <c>SELECT CASE</c> written as a block <c>IF</c>, or nothing where it has none.</summary>
    /// <param name="table">The names of the unit as it was read.</param>
    /// <exception cref="FortranAnalysisException">A <c>SELECT CASE</c> is malformed or of a kind not handled yet.</exception>
    public static ProgramUnit? TryLower(SymbolTable table)
    {
        if (!Has(table.Unit.Body))
        {
            return null;
        }

        var lowering = new SelectCaseLowering(table);
        var body = lowering.Lower(table.Unit.Body);
        return table.Unit with { Body = lowering.DeclareMade(body) };
    }

    private static bool Has(IReadOnlyList<Construct> body) => body.Any(construct => construct switch
    {
        Construct.If block => block.Branches[0].Header.Statement is Statement.SelectCase || block.Branches.Any(branch => Has(branch.Body)),
        Construct.Loop loop => Has(loop.Body),
        _ => false,
    });

    private static SourceStatement ToPlain(SourceStatement source) =>
        source with { Label = null, LeadingComments = [], InteriorComments = [] };

    private static Expression.Binary Combine(BinaryOperator op, Expression left, Expression right) => new(op, left, right);

    private List<Construct> Lower(IReadOnlyList<Construct> body)
    {
        var lowered = new List<Construct>();
        foreach (var construct in body)
        {
            switch (construct)
            {
                case Construct.If { Branches: [{ Header.Statement: Statement.SelectCase select } opening, ..] } block:
                    lowered.AddRange(LowerSelect(select, opening.Header.Source, [.. block.Branches.Skip(1)], block.End.Source));
                    break;
                case Construct.If block:
                    lowered.Add(block with { Branches = [.. block.Branches.Select(branch => branch with { Body = Lower(branch.Body) })] });
                    break;
                case Construct.Loop loop:
                    // A loop that ends at a labelled statement has that
                    // statement as its last and as its end; a SELECT CASE
                    // cannot be that statement, so the end stays as it is.
                    lowered.Add(loop with { Body = Lower(loop.Body) });
                    break;
                default:
                    lowered.Add(construct);
                    break;
            }
        }

        return lowered;
    }

    private List<Construct> LowerSelect(Statement.SelectCase select, SourceStatement first, IReadOnlyList<IfBranch> cases, SourceStatement end)
    {
        var at = new SourceLocation(first.Line, null);
        var plain = ToPlain(first);
        var type = _typer.ResolveType(select.Selector, at);
        if (type is not (DataType.Integer or DataType.Logical or DataType.Character))
        {
            throw at.Error("The value of a SELECT CASE is a whole number, a logical or text.");
        }

        if (cases.Count(branch => ((Statement.Case)branch.Header.Statement).IsDefault) > 1)
        {
            throw at.Error("A SELECT CASE has CASE DEFAULT more than once.");
        }

        // The value is worked out once. Text has a length a variable made
        // here would have to be given, so it stays where it stands, which
        // is right as long as working it out again changes nothing.
        var lowered = new List<Construct>();
        var selector = select.Selector;
        if (selector is not (Expression.Name or Expression.Literal))
        {
            if (type == DataType.Character)
            {
                if (HasCall(selector))
                {
                    throw at.Error("The value of a SELECT CASE is text that a function gives, which is not handled yet; give it to a variable first.");
                }
            }
            else
            {
                var name = MakeName(type);
                lowered.Add(new Construct.Simple(new ParsedStatement(new Statement.Assignment(new Expression.Name(name), selector), first)));
                selector = new Expression.Name(name);
                first = plain;
            }
        }

        // The cases in the order they stand, and CASE DEFAULT last
        // wherever it stood: no value is of two cases, so the order of
        // the others changes nothing.
        var chosen = cases.Where(branch => !((Statement.Case)branch.Header.Statement).IsDefault).ToList();
        var otherwise = cases.FirstOrDefault(branch => ((Statement.Case)branch.Header.Statement).IsDefault);
        if (chosen.Count == 0)
        {
            // Nothing to choose among: what CASE DEFAULT holds is done,
            // and the value was still worked out where it had to be.
            if (otherwise is not null)
            {
                lowered.AddRange(Lower(otherwise.Body));
            }

            return lowered;
        }

        var branches = new List<IfBranch>();
        foreach (var branch in chosen)
        {
            var location = new SourceLocation(branch.Header.Source.Line, null);
            var condition = ((Statement.Case)branch.Header.Statement).Ranges
                .Select(range => ToCondition(selector, type, range, location))
                .Aggregate((any, one) => Combine(BinaryOperator.Or, any, one));

            // The first branch has the label and the comments of the
            // SELECT CASE, where the value took none, and its own after.
            var source = branches.Count == 0
                ? first with { LeadingComments = [.. first.LeadingComments, .. branch.Header.Source.LeadingComments], InteriorComments = [.. first.InteriorComments, .. branch.Header.Source.InteriorComments] }
                : branch.Header.Source;
            Statement header = branches.Count == 0 ? new Statement.BlockIf(condition) : new Statement.ElseIf(condition);
            branches.Add(new IfBranch(new ParsedStatement(header, source), Lower(branch.Body)));
        }

        if (otherwise is not null)
        {
            branches.Add(new IfBranch(new ParsedStatement(new Statement.Else(), otherwise.Header.Source), Lower(otherwise.Body)));
        }

        lowered.Add(new Construct.If(branches, new ParsedStatement(new Statement.EndIf(), end)));
        return lowered;
    }

    // That the value is of a case: equal to its one value, or within its
    // run. Logicals are compared as logicals are.
    private Expression.Binary ToCondition(Expression selector, DataType type, CaseRange range, SourceLocation at)
    {
        foreach (var value in new[] { range.Low, range.High })
        {
            if (value is not null && _typer.ResolveType(value, at) != type)
            {
                throw at.Error("A value of a CASE is not of the type of the value its SELECT CASE chooses by.");
            }
        }

        if (!range.IsRange)
        {
            return Combine(type == DataType.Logical ? BinaryOperator.Equivalent : BinaryOperator.Equal, selector, range.Low!);
        }

        if (type == DataType.Logical)
        {
            throw at.Error("A run of values in a CASE is of whole numbers or of text, and not of logicals.");
        }

        var least = range.Low is null ? null : Combine(BinaryOperator.GreaterOrEqual, selector, range.Low);
        var greatest = range.High is null ? null : Combine(BinaryOperator.LessOrEqual, selector, range.High);
        return least is not null && greatest is not null ? Combine(BinaryOperator.And, least, greatest) : (least ?? greatest)!;
    }

    // Whether working an expression out calls a function of the program's.
    private bool HasCall(Expression expression) =>
        NameWalker.NamesIn(expression).Any(name => _table.Find(name) is { Kind: SymbolKind.ExternalFunction or SymbolKind.StatementFunction });

    private string MakeName(DataType type)
    {
        for (var number = _made.Count + 1; ; number++)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"S_{number}");
            if (_table.Find(name) is null && _made.TrueForAll(made => made.Name != name))
            {
                _made.Add((name, type));
                return name;
            }
        }
    }

    // The variables made are declared before the first statement that
    // does something.
    private List<Construct> DeclareMade(List<Construct> body)
    {
        if (_made.Count == 0)
        {
            return body;
        }

        var first = body.FindIndex(construct => construct is not Construct.Simple { Statement: var parsed } || !IsSpecification(parsed));
        var source = ToPlain(body[first] switch
        {
            Construct.Simple simple => simple.Statement.Source,
            Construct.If block => block.Branches[0].Header.Source,
            Construct.Loop loop => loop.Header.Source,
            _ => _table.Unit.End.Source,
        });
        body.InsertRange(first, _made.GroupBy(made => made.Type).Select(Construct (group) => new Construct.Simple(new ParsedStatement(
            new Statement.TypeDeclaration(new TypeSpecification(group.Key, null), [.. group.Select(made => new DeclaredEntity(made.Name, [], null))]),
            source))));
        return body;
    }

    private bool IsSpecification(ParsedStatement parsed) => parsed.Statement
        is Statement.TypeDeclaration or Statement.Dimension or Statement.Parameter or Statement.ImplicitNone or Statement.Implicit
        or Statement.Save or Statement.Common or Statement.External or Statement.Intrinsic or Statement.Include or Statement.Data
        or Statement.Equivalence or Statement.FormatSpecification
        || _table.StatementFunctions.Contains(parsed);
}
