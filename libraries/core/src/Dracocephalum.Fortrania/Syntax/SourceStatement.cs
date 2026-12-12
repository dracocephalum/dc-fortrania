namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// One whole statement as a reader of source gives it: the line it began
/// on joined with the lines that continue it, carrying the comments that
/// came with it. It is what the lexer reads; nothing after the reader
/// needs to know which form the source was in, or about columns.
/// </summary>
/// <param name="Label">The statement's label, or <see langword="null"/> when there is none.</param>
/// <param name="Text">
/// The statement, from every line of it joined in order, with blanks
/// trimmed from both ends: of fixed form, columns 7 to 72. Blanks inside
/// it are kept, because they count within a character constant.
/// </param>
/// <param name="Line">The one-based number of the initial line.</param>
/// <param name="LeadingComments">The comment and blank lines that precede the statement, as written.</param>
/// <param name="InteriorComments">The comment and blank lines that sit between its continuation lines, as written.</param>
internal sealed record SourceStatement(
    int? Label,
    string Text,
    int Line,
    IReadOnlyList<string> LeadingComments,
    IReadOnlyList<string> InteriorComments);
