using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Gives what a module shows to the units that use it, from the names of
/// the module once they are gathered. A module of constants is all that is
/// taken yet: one that has a variable, a procedure or a type is refused.
/// </summary>
internal static class ModuleSummarizer
{
    /// <summary>Gives what a module shows.</summary>
    /// <param name="table">The names of the module.</param>
    /// <param name="owner">The class the module is written into, as the target language names it in full.</param>
    /// <exception cref="FortranAnalysisException">The module has something other than named constants, or a constant whose value is not known when translating.</exception>
    public static ModuleExports Summarize(SymbolTable table, string owner) => Summarize(table, owner, _ => null);

    /// <summary>Gives what a module shows, which may use procedures of other modules and shows them in its turn.</summary>
    /// <param name="table">The names of the module.</param>
    /// <param name="owner">The class of the library the module is written into, with its namespace.</param>
    /// <param name="resolveModule">What gives a module by its name, in upper case, or nothing where no source has one.</param>
    /// <returns>The module's name and what it shows, but for the procedures of its own, which its translation adds.</returns>
    /// <exception cref="FortranAnalysisException">The module has something that is not handled yet.</exception>
    public static ModuleExports Summarize(SymbolTable table, string owner, Func<string, ModuleExports?> resolveModule)
    {
        ArgumentNullException.ThrowIfNull(resolveModule);
        ArgumentNullException.ThrowIfNull(table);
        var name = ((Statement.Module)table.Unit.Header!.Statement).Name;
        foreach (var construct in table.Unit.Body)
        {
            // A procedure named as another unit's is one a USE brought in:
            // the statement is written for it, and tells where it is from.
            if (construct is not Construct.Simple
                {
                    Statement.Statement: Statement.TypeDeclaration or Statement.Parameter or Statement.ImplicitNone or Statement.Implicit or Statement.External { Origins.Count: > 0 },
                })
            {
                var line = construct switch
                {
                    Construct.Simple simple => simple.Statement.Source.Line,
                    Construct.If block => block.Branches[0].Header.Source.Line,
                    Construct.Loop loop => loop.Header.Source.Line,
                    _ => table.Unit.Header.Source.Line,
                };
                throw new SourceLocation(line, null).Error(
                    $"The module {name} has something other than the declaration of a named constant, which is not handled yet: a module of constants is.");
            }
        }

        var evaluator = new ConstantEvaluator(table);
        var constants = new List<ModuleConstant>();
        var procedures = new List<ModuleProcedure>();
        foreach (var symbol in table.Symbols)
        {
            // A function of the language that a constant is worked out
            // by is a name of the module's too, and none it shows.
            if (symbol.Kind == SymbolKind.IntrinsicFunction)
            {
                continue;
            }

            var at = new SourceLocation(symbol.Line, null);
            if (symbol.Origin is { } origin && symbol.GlobalName != symbol.Name)
            {
                var shown = resolveModule(origin.Module)?.Procedures.FirstOrDefault(procedure => procedure.Origin == origin)
                    ?? throw at.Error($"{origin.Name} of the module {origin.Module} is not found again.");
                procedures.Add(shown with { Name = symbol.Name });
                continue;
            }

            if (symbol.Kind != SymbolKind.Constant)
            {
                throw at.Error($"{symbol.Name} of the module {name} is no named constant; a variable of a module is not handled yet.");
            }

            var length = symbol.Type is { Type: DataType.Character, Length.Value: { } declared }
                ? (evaluator.TryEvaluate(declared, symbol.Line) as Constant.Integer)?.Value
                    ?? throw at.Error($"The length of {symbol.Name} is not known when translating.")
                : (int?)null;
            constants.Add(new ModuleConstant(symbol.Name, evaluator.GetValue(symbol), length));
        }

        return new ModuleExports(name, owner, constants) { Procedures = procedures };
    }
}
