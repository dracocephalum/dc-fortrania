namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// A common block as one program unit declares it: the block's name and
/// the unit's own variables in it, in the order they take their places.
/// Another unit may lay the same block out with other variables; only the
/// storage is shared.
/// </summary>
/// <param name="Name">The block's name, in upper case; empty for blank common.</param>
/// <param name="Members">The names of the unit's variables in the block, in order.</param>
/// <param name="IsSaved">Whether a <c>SAVE</c> statement of the unit names the block.</param>
internal sealed record CommonBlock(string Name, IReadOnlyList<string> Members, bool IsSaved);
