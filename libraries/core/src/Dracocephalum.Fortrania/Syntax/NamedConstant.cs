namespace Dracocephalum.Fortrania.Syntax;

/// <summary>One definition in a <c>PARAMETER</c> statement.</summary>
/// <param name="Name">The constant's name, in upper case.</param>
/// <param name="Value">The constant expression that gives its value.</param>
internal sealed record NamedConstant(string Name, Expression Value)
{
    /// <summary>
    /// Gets where the constant was brought in from, where a <c>USE</c>
    /// brought it in: the module and its name there. Nothing for one the
    /// unit declares itself.
    /// </summary>
    public ModuleOrigin? Origin { get; init; }
}
