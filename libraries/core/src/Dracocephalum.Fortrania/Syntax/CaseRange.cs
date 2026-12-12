namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// One of the values a <c>CASE</c> is for: a single value, <c>3</c>, or a
/// run of them, <c>4:6</c>, either end of which may be left out for
/// everything below or above.
/// </summary>
/// <param name="Low">The value, or the least of the run; <see langword="null"/> for a run with no least.</param>
/// <param name="High">The greatest of the run; <see langword="null"/> for a single value and for a run with no greatest.</param>
/// <param name="IsRange">Whether it is a run, written with a colon.</param>
internal sealed record CaseRange(Expression? Low, Expression? High, bool IsRange);
