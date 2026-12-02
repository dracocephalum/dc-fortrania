namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Requests for a file as a statement would make them, for tests that ask
/// a provider directly.
/// </summary>
internal static class FileRequests
{
    // A request says whose input and output it is for; these are for no
    // program's, and nothing is ever opened here.
    private static readonly FortranIOContext Detached = new(new FortranIO());

    public static FortranFileRequest Request(string name, FortranFileStatus status = FortranFileStatus.Unknown) =>
        new() { IO = Detached, ProgramUnit = ProgramUnits.Caller, Name = name, Status = status };
}
