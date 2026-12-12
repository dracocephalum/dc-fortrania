namespace Dracocephalum.Fortrania.Translation;

/// <summary>
/// How the lines of a source file are laid out, which says which reader
/// turns them into statements.
/// </summary>
public enum SourceForm
{
    /// <summary>
    /// As FORTRAN 77 has it: a label in columns 1 to 5, a mark in column 6
    /// on a line that continues another, the statement in columns 7 to 72.
    /// </summary>
    Fixed,

    /// <summary>
    /// As Fortran 90 has it: a statement anywhere on its line, an
    /// ampersand at the end of a line that goes on, an exclamation mark
    /// before a comment.
    /// </summary>
    Free,
}
