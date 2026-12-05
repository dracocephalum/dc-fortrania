using System.Diagnostics.CodeAnalysis;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The files a program changed that a <see cref="FortranIO"/> keeps in
/// memory, found among its files, for tests of what is kept.
/// </summary>
internal static class KeptFiles
{
    public static IReadOnlyList<string> GetNames(FortranIO io) =>
        [.. io.FileEntries.Where(IsChangedAndKept).Select(entry => entry.Name)];

    public static bool TryOpenRead(FortranIO io, string name, [NotNullWhen(true)] out Stream? stream)
    {
        var entry = io.FileEntries.FirstOrDefault(entry => IsChangedAndKept(entry) && entry.Name == name);
        if (entry is not null && entry.TryOpen(out var file))
        {
            stream = new FortranFileStream(file);
            return true;
        }

        stream = null;
        return false;
    }

    private static bool IsChangedAndKept(FortranFileEntry entry) =>
        entry.IsKept && entry.Change is FortranFileChange.Written or FortranFileChange.Made;
}
