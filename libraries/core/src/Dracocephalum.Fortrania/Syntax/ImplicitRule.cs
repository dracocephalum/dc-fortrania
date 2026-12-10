namespace Dracocephalum.Fortrania.Syntax;

/// <summary>One range of letters of an <c>IMPLICIT</c> statement, with the type it gives.</summary>
/// <param name="Type">The type a name takes that begins with one of the letters and is given none by a statement.</param>
/// <param name="First">The first letter of the range, in upper case.</param>
/// <param name="Last">The last letter of the range, which is <paramref name="First"/> for a letter by itself.</param>
internal sealed record ImplicitRule(TypeSpecification Type, char First, char Last);
