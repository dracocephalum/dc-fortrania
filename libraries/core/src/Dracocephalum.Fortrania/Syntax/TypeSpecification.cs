namespace Dracocephalum.Fortrania.Syntax;

/// <summary>The type at the start of a type statement or a function statement.</summary>
/// <param name="Type">The type named.</param>
/// <param name="Length">The length given with it, or <see langword="null"/> when none is.</param>
internal sealed record TypeSpecification(DataType Type, LengthSpecification? Length)
{
    /// <summary>
    /// Gets the kind the type is given in parentheses, <c>REAL(WP)</c> or
    /// <c>REAL(KIND=WP)</c>, as Fortran 90 has it; nothing where none is
    /// written. It stands only until kinds are written as the types they
    /// name: nothing after that meets one.
    /// </summary>
    public Expression? Kind { get; init; }
}
