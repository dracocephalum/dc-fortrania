namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// A source file split into statements, by the reader of its form. Every
/// physical line of the file is accounted for: it is part of a statement's
/// text, one of a statement's comments, or one of the trailing comments.
/// </summary>
/// <param name="Statements">The statements, in source order.</param>
/// <param name="TrailingComments">The comment and blank lines after the last statement, as written.</param>
internal sealed record SourceStatements(
    IReadOnlyList<SourceStatement> Statements,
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
    /// that may be cut off from the statement: it goes past column 80,
    /// or the file is one where no more than half the lines have anything
    /// there, and so no deck of numbered cards. It is not read. None in
    /// free form, where a line is read to its end.
    /// </summary>
    public int CutLines { get; init; }

    /// <summary>Gets the first such line, from one, or zero where there is none.</summary>
    public int FirstCutLine { get; init; }
}
