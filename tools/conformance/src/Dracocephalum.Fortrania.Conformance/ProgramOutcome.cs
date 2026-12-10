namespace Dracocephalum.Fortrania.Conformance;

/// <summary>What became of one program of a suite, run both ways.</summary>
/// <param name="Name">The program's name, which is its file's without the extension.</param>
/// <param name="IsSame">Whether the translation printed what the reference compiler's build printed, and ended as it did.</param>
/// <param name="Lines">The lines the reference compiler's build printed.</param>
/// <param name="Difference">What differs, in a few words; empty where nothing does.</param>
internal sealed record ProgramOutcome(string Name, bool IsSame, int Lines, string Difference);
