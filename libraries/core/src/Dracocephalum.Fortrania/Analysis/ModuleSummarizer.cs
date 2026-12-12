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
    public static ModuleExports Summarize(SymbolTable table, string owner)
    {
        ArgumentNullException.ThrowIfNull(table);
        var name = ((Statement.Module)table.Unit.Header!.Statement).Name;
        foreach (var construct in table.Unit.Body)
        {
            if (construct is not Construct.Simple { Statement.Statement: Statement.TypeDeclaration or Statement.Parameter or Statement.ImplicitNone or Statement.Implicit })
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
        foreach (var symbol in table.Symbols)
        {
            // A function of the language that a constant is worked out
            // by is a name of the module's too, and none it shows.
            if (symbol.Kind == SymbolKind.IntrinsicFunction)
            {
                continue;
            }

            var at = new SourceLocation(symbol.Line, null);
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

        return new ModuleExports(name, owner, constants);
    }
}
