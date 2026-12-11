using System.Text.Json;
using Dracocephalum.Fortrania.Translation;

namespace Dracocephalum.Fortrania.Conformance;

/// <summary>
/// Shows that a suite kept with the tool is what its publisher handed
/// out, and the alteration its README states and no other. The archive
/// is fetched from the address the suite names and checked against the
/// hash it names, as sources of a translation are; the alteration is
/// made to what the archive holds; and each file is set against the one
/// kept, byte for byte.
/// </summary>
/// <remarks>
/// The alteration is one, and the same for any suite: a program whose
/// first line is there again as its third, a line put before a program
/// that has the same line of its own, with an empty one between, has
/// those first two lines taken off. No compiler takes such a file, and
/// nothing of the program is lost.
/// </remarks>
internal static class SuiteVerifier
{
    private const byte LineFeed = 10;
    private const byte CarriageReturn = 13;
    private const byte Blank = 32;

    // The last column of a line of the fixed form that is read.
    private const int LastColumn = 72;

    /// <summary>Verifies a suite.</summary>
    /// <param name="options">The suite and where to work.</param>
    /// <param name="output">Where what is found is written.</param>
    /// <param name="error">Where what went wrong is written.</param>
    /// <param name="handler">What answers the request for the archive, in place of the network; for tests.</param>
    /// <returns><see cref="ConformanceCommand.Agreed"/> where the suite kept is the archive with the alteration, and <see cref="ConformanceCommand.Differed"/> otherwise.</returns>
    public static int Run(VerifyOptions options, TextWriter output, TextWriter error, HttpMessageHandler? handler = null)
    {
        var description = Path.Combine(options.Suite, VerifyOptions.SourceFileName);
        if (!File.Exists(description))
        {
            error.WriteLine($"The folder {options.Suite} has no {VerifyOptions.SourceFileName}, which says where the suite's archive is.");
            return ConformanceCommand.Differed;
        }

        TranslationOptions.VariableOptions? source;
        try
        {
            source = JsonSerializer.Deserialize<TranslationOptions.VariableOptions>(File.ReadAllText(description), TranslationJson.Default);
        }
        catch (JsonException exception)
        {
            error.WriteLine($"{description} cannot be read: {exception.Message}");
            return ConformanceCommand.Differed;
        }

        if (Directory.Exists(options.Work))
        {
            Directory.Delete(options.Work, recursive: true);
        }

        var fetched = Path.Combine(options.Work, "fetched");
        var fetcher = new SourceFetcher(new TranslationRunOptions { HttpHandler = handler });
        if (source is null)
        {
            error.WriteLine($"{description} is empty.");
            return ConformanceCommand.Differed;
        }

        if (fetcher.Fill(source, fetched) is { } refused)
        {
            error.WriteLine(refused);
            return ConformanceCommand.Differed;
        }

        var altered = 0;
        var differing = new List<string>();
        var names = Directory.GetFiles(fetched).Select(Path.GetFileName).OfType<string>().Where(name => name != SourceFetcher.MarkerName).Order(StringComparer.Ordinal).ToList();
        foreach (var name in names)
        {
            var kept = Path.Combine(options.Suite, name);
            if (!File.Exists(kept))
            {
                differing.Add($"{name} is in the archive and is not kept.");
                continue;
            }

            var published = File.ReadAllBytes(Path.Combine(fetched, name));
            var expected = TakeOffDoubledFirstLine(published);
            altered += expected.Length == published.Length ? 0 : 1;
            if (!expected.SequenceEqual(File.ReadAllBytes(kept)))
            {
                differing.Add($"{name} is not what the archive has{(expected.Length == published.Length ? string.Empty : ", its doubled first line taken off")}.");
            }
        }

        // What the suite's folder has of its own, beside what the
        // archive has: what describes it.
        foreach (var name in Directory.GetFiles(options.Suite).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
        {
            if (!names.Contains(name) && name is not (VerifyOptions.SourceFileName or "README.md"))
            {
                differing.Add($"{name} is kept and is not in the archive.");
            }
        }

        foreach (var line in differing)
        {
            output.WriteLine(line);
        }

        output.WriteLine(differing.Count == 0
            ? $"The suite kept is the archive at {source.Url}: {names.Count} files, {altered} of them with a doubled first line taken off and nothing else altered."
            : $"The suite kept is not the archive at {source.Url}: {differing.Count} of {names.Count} files differ.");
        return differing.Count == 0 ? ConformanceCommand.Agreed : ConformanceCommand.Differed;
    }

    /// <summary>Takes the first two lines off a file whose first line is there again as its third.</summary>
    /// <param name="file">The bytes of the file.</param>
    /// <returns>The file from its third line where the first is the third, blanks and what is past column 72 aside; the file as it is otherwise.</returns>
    internal static ReadOnlySpan<byte> TakeOffDoubledFirstLine(ReadOnlySpan<byte> file)
    {
        var first = file.IndexOf(LineFeed);
        if (first < 0)
        {
            return file;
        }

        var second = file[(first + 1)..].IndexOf(LineFeed);
        if (second < 0)
        {
            return file;
        }

        var rest = file[(first + second + 2)..];
        var third = rest.IndexOf(LineFeed);
        var line = Significant(file[..first]);
        return line.Length > 0 && line.SequenceEqual(Significant(third < 0 ? rest : rest[..third])) ? rest : file;
    }

    // What of a line is read, without its blanks.
    private static byte[] Significant(ReadOnlySpan<byte> line)
    {
        var read = line.Length > LastColumn ? line[..LastColumn] : line;
        var kept = new List<byte>(read.Length);
        foreach (var value in read)
        {
            if (value is not (Blank or CarriageReturn))
            {
                kept.Add(value);
            }
        }

        return [.. kept];
    }
}
