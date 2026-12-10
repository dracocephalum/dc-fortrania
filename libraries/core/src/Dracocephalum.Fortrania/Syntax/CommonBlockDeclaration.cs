namespace Dracocephalum.Fortrania.Syntax;

/// <summary>One block of a <c>COMMON</c> statement with the variables the statement puts in it.</summary>
/// <param name="Name">The block's name, in upper case; empty for blank common, which has none.</param>
/// <param name="Entities">The variables, in the order they take their places; a length of its own is not part of this statement.</param>
internal sealed record CommonBlockDeclaration(string Name, IReadOnlyList<DeclaredEntity> Entities);
