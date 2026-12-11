namespace Dracocephalum.Fortrania.Conformance;

/// <summary>What the verify command is asked: which suite kept with the tool, and where to work.</summary>
internal sealed class VerifyOptions
{
    /// <summary>
    /// The name of the file beside a suite that says where its publisher's
    /// archive is: its address and its hash, as a variable of a
    /// translation's settings that is downloaded says them.
    /// </summary>
    public const string SourceFileName = "source.json";

    /// <summary>Gets the folder of the suite, which has a <see cref="SourceFileName"/>.</summary>
    public required string Suite { get; init; }

    /// <summary>Gets the folder the archive is fetched and expanded under. It is emptied first.</summary>
    public required string Work { get; init; }
}
