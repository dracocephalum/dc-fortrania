namespace Dracocephalum.Fortrania.Emit;

/// <summary>A common block as one program unit uses it: its name, and the bytes the unit's variables take of it.</summary>
/// <param name="Name">The block's name, in upper case; empty for blank common.</param>
/// <param name="Size">The bytes from the block's first to the last the unit lays a variable on.</param>
internal sealed record EmittedCommonBlock(string Name, long Size)
{
    /// <summary>Gets the method that stores the block's first values, where the unit is a block data subprogram that has some for it.</summary>
    public string? Initializer { get; init; }
}
