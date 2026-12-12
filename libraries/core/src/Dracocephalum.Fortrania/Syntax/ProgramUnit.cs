namespace Dracocephalum.Fortrania.Syntax;

/// <summary>A program unit: everything from its first statement to its <c>END</c>.</summary>
/// <param name="Header">
/// The statement that names it: <see cref="Statement.Program"/>,
/// <see cref="Statement.Subroutine"/>, <see cref="Statement.Function"/> or
/// <see cref="Statement.BlockData"/>. It is <see langword="null"/> for a main
/// program written without a <c>PROGRAM</c> statement.
/// </param>
/// <param name="Body">
/// Everything between the two, in source order. Declarations are not set
/// apart from what executes: which of the two a statement is can depend on
/// what has been declared.
/// </param>
/// <param name="End">The <c>END</c>.</param>
internal sealed record ProgramUnit(ParsedStatement? Header, IReadOnlyList<Construct> Body, ParsedStatement End)
{
    /// <summary>
    /// Gets the comment and blank lines after the <c>END</c>, as written:
    /// those of the file after its last unit, given to that unit, and none
    /// for any other unit, since what comes before a unit is that unit's.
    /// </summary>
    public IReadOnlyList<string> TrailingComments { get; init; } = [];

    /// <summary>
    /// Gets the procedures that stand inside the unit after its
    /// <c>CONTAINS</c>, as Fortran 90 has them: those of a module, or
    /// those of a procedure, which no other unit can call. None for a unit
    /// of FORTRAN 77.
    /// </summary>
    public IReadOnlyList<ProgramUnit> Contained { get; init; } = [];
}
