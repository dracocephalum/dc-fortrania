using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>One argument of a call, as the called procedure has to take it.</summary>
/// <param name="Kind">What is passed.</param>
/// <param name="Type">Its type; <see langword="null"/> for a procedure that has none in the calling unit.</param>
/// <param name="Name">
/// The variable, array or procedure passed, by its name in the calling unit;
/// <see langword="null"/> for a <see cref="ActualArgumentKind.Value"/>.
/// </param>
internal sealed record ActualArgument(ActualArgumentKind Kind, DataType? Type, string? Name)
{
    /// <summary>
    /// Gets the subscripts of an <see cref="ActualArgumentKind.ArrayElement"/>
    /// as one line of text, the same for two written alike; <see langword="null"/>
    /// for anything else. Two elements of one array whose subscripts differ
    /// here may still be one element.
    /// </summary>
    public string? Subscripts { get; init; }

    /// <summary>
    /// Gets a value indicating whether what is passed is a Hollerith
    /// constant, which a procedure may take as a number or an array of
    /// numbers as well as text: it is its characters either way.
    /// </summary>
    public bool IsHollerith { get; init; }
}
