namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// A fixed-form source file split into statements. Every physical line of
/// the file is accounted for: it is part of a statement's text, one of a
/// statement's comments, or one of the trailing comments.
/// </summary>
/// <param name="Statements">The statements, in source order.</param>
/// <param name="TrailingComments">The comment and blank lines after the last statement, as written.</param>
internal sealed record FixedFormSource(
    IReadOnlyList<FixedFormStatement> Statements,
    IReadOnlyList<string> TrailingComments)
{
    /// <summary>
    /// Gets how many carriage returns that ended no line were taken out
    /// of the file's lines: <see cref="SourceLines"/> has when one is.
    /// </summary>
    public int StrayCarriageReturns { get; init; }

    /// <summary>Gets the line the first of them was taken out of, from one, or zero where there is none.</summary>
    public int FirstStrayLine { get; init; }

    /// <summary>
    /// Gets how many lines of statements have something past column 72
    /// that looks cut off from the statement, and not like the number of
    /// a card: it goes past column 80, or, in a file where few lines have
    /// anything there, is not letters, digits and blanks that end with a
    /// digit. It is not read.
    /// </summary>
    public int CutLines { get; init; }

    /// <summary>Gets the first such line, from one, or zero where there is none.</summary>
    public int FirstCutLine { get; init; }
}
