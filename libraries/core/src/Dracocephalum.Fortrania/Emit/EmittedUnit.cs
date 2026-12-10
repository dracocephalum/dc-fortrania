namespace Dracocephalum.Fortrania.Emit;

/// <summary>A program unit as the emitter wrote it: the text, and what the text takes of the machine.</summary>
/// <param name="Text">The text of the C# source file.</param>
/// <param name="Methods">The methods written, one per entry point, in the order written.</param>
/// <param name="UnalignedVariables">The variables placed off their type's alignment, in the order the unit lays them out.</param>
/// <param name="WidenedArguments">The calls that pass a 4-byte number where an 8-byte one is taken, each once, in the order written.</param>
internal sealed record EmittedUnit(
    string Text,
    IReadOnlyList<EmittedMethod> Methods,
    IReadOnlyList<UnalignedVariable> UnalignedVariables,
    IReadOnlyList<WidenedArgument> WidenedArguments)
{
    /// <summary>Gets the common blocks the unit names, each with the bytes the unit takes of it, in the order it first names them.</summary>
    public IReadOnlyList<EmittedCommonBlock> CommonBlocks { get; init; } = [];

    /// <summary>Gets what whoever translates is to be told of the unit, each once, in the order written.</summary>
    public IReadOnlyList<EmittedWarning> Warnings { get; init; } = [];

    // The unit as a tree, which the text was written from, for a pass to be
    // made over it once what the pass needs is known of the whole program.
    internal TreeFile? File { get; init; }
}
