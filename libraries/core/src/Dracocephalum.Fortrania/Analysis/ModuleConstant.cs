using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>A named constant a module shows to the units that use it.</summary>
/// <param name="Name">Its name, in upper case.</param>
/// <param name="Value">Its value.</param>
/// <param name="Length">For text, how many characters it is declared to have; nothing for any other.</param>
internal sealed record ModuleConstant(string Name, Constant Value, int? Length = null)
{
    /// <summary>Gets the type of the constant.</summary>
    public DataType Type => Value.Type;
}
