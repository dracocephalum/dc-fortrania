namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Requests for a file as a statement would make them, for tests that ask
/// a provider directly.
/// </summary>
internal static class FileRequests
{
    // A request says whose input and output it is for; these are for no
    // program's, and nothing is ever opened here.
    private static readonly FortranIOContext Detached = new(TestFortran.CreateIO());

    public static FortranFileRequest Request(string name, FortranFileStatus status = FortranFileStatus.Unknown) =>
        new() { IO = Detached, ProgramUnit = ProgramUnits.Caller, Name = name, Status = status };

    // A file on a disk of memory as a program would leave it, made and
    // written: one that may be written, replaced and deleted, where a file
    // the host mounts may not.
    public static void MakeFile(MemoryFileProvider provider, string name, ReadOnlySpan<byte> bytes)
    {
        using var file = provider.Open(Request(name, FortranFileStatus.Replace));
        file.Write(0, bytes);
    }
}
