using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Writes each reference to a name that stands for several procedures as
/// a reference to the one of them its arguments suit, so that everything
/// after it finds a procedure of one name, as FORTRAN 77 has them.
/// </summary>
/// <remarks>
/// A procedure suits where it takes as many arguments as are given, and
/// each is of the type and of the number of dimensions the procedure
/// declares for it. The language makes sure that at most one does. What
/// is given under a name, and a name of this kind passed on as an
/// argument, are not handled yet and refused.
/// </remarks>
internal sealed class GenericLowering
{
    private readonly SymbolTable _table;
    private readonly ExpressionTyper _typer;
    private readonly Dictionary<string, List<(string Local, ProcedureInterface Interface)>> _generics = new(StringComparer.Ordinal);

    private GenericLowering(SymbolTable table, IEnumerable<Statement.Generic> generics, Func<string, ModuleExports?> resolveModule)
    {
        _table = table;
        _typer = new ExpressionTyper(table);
        foreach (var generic in generics)
        {
            _generics[generic.Name] =
            [
                .. generic.Specifics.Select(local =>
                {
                    var origin = table.Find(local)!.Origin!;
                    var found = resolveModule(origin.Module)?.Procedures.FirstOrDefault(procedure => procedure.Origin == origin)
                        ?? throw new SourceLocation(table.Find(local)!.Line, null).Error($"{origin.Name} of the module {origin.Module} is not found again.");
                    return (local, found.Interface);
                }),
            ];
        }
    }

    /// <summary>
    /// Gives a unit with each reference to a name that stands for several
    /// procedures written as a reference to one of them, or nothing where
    /// the unit has no such name. A module keeps its own as they are: it
    /// refers to none, and shows them to the units that use it.
    /// </summary>
    /// <param name="table">The names of the unit as it was read.</param>
    /// <param name="resolveModule">What gives a module by its name, in upper case, or nothing where no source has one.</param>
    /// <exception cref="FortranAnalysisException">No procedure suits a reference, or a name of this kind is used in a way not handled yet.</exception>
    public static ProgramUnit? TryLower(SymbolTable table, Func<string, ModuleExports?> resolveModule)
    {
        var generics = table.Unit.Body
            .Select(construct => (construct as Construct.Simple)?.Statement.Statement)
            .OfType<Statement.Generic>()
            .ToList();
        if (generics.Count == 0 || table.Unit.Header?.Statement is Statement.Module)
        {
            return null;
        }

        var lowering = new GenericLowering(table, generics, resolveModule);
        var body = table.Unit.Body.Where(construct => construct is not Construct.Simple { Statement.Statement: Statement.Generic });
        return table.Unit with { Body = SyntaxRewriter.Rewrite([.. body], lowering.Lower) };
    }

    private ParsedStatement Lower(ParsedStatement parsed)
    {
        var at = new SourceLocation(parsed.Source.Line, null);
        var rewritten = SyntaxRewriter.Rewrite(parsed.Statement, expression => SyntaxRewriter.Rewrite(expression, part => TryChoose(part, at)));
        return parsed with { Statement = ChooseCalled(rewritten, at) };
    }

    // A CALL names its procedure outside any expression, and may stand
    // after a logical IF.
    private Statement ChooseCalled(Statement statement, SourceLocation at) => statement switch
    {
        Statement.Call call when _generics.ContainsKey(call.Name) => call with { Name = Choose(call.Name, call.Arguments, at) },
        Statement.LogicalIf logical => logical with { Body = ChooseCalled(logical.Body, at) },
        _ => statement,
    };

    private Expression? TryChoose(Expression part, SourceLocation at)
    {
        switch (part)
        {
            case Expression.Name name when _generics.ContainsKey(name.Identifier):
                throw at.Error($"{name.Identifier} stands for several procedures and is named without arguments, which is not handled yet.");

            // Its arguments first: one of them may be such a reference
            // too, and its type is what the one chosen gives.
            case Expression.Reference reference when _generics.ContainsKey(reference.Identifier):
                IReadOnlyList<Expression> arguments = [.. reference.Arguments.Select(argument => SyntaxRewriter.Rewrite(argument, inner => TryChoose(inner, at)))];
                return reference with { Identifier = Choose(reference.Identifier, arguments, at), Arguments = arguments };
            default:
                return null;
        }
    }

    private string Choose(string name, IReadOnlyList<Expression> arguments, SourceLocation at)
    {
        if (arguments.Any(argument => argument is Expression.NamedArgument))
        {
            throw at.Error($"{name} stands for several procedures and is given an argument under a name, which is not handled yet.");
        }

        var given = arguments.Select(argument => (Type: _typer.ResolveArgumentType(argument, at), Rank: GetRank(argument))).ToList();
        var suited = _generics[name]
            .Where(specific => specific.Interface.Arguments.Count == given.Count
                && specific.Interface.Arguments.Zip(given).All(pair => pair.First.Type == pair.Second.Type && pair.First.Rank == pair.Second.Rank))
            .ToList();
        return suited.Count switch
        {
            1 => suited[0].Local,
            0 => throw at.Error($"None of the procedures {name} stands for takes the arguments it is given here, by their number, types and dimensions."),
            _ => throw at.Error($"More than one of the procedures {name} stands for takes the arguments it is given here."),
        };
    }

    // How many dimensions an argument has: those of an array given whole,
    // and none for anything else.
    private int GetRank(Expression argument) =>
        argument is Expression.Name name && _table.Find(name.Identifier) is { IsArray: true } array ? array.Dimensions.Count : 0;
}
