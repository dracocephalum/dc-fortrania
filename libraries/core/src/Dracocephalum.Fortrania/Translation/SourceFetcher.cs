using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Dracocephalum.Fortrania.Translation;

/// <summary>
/// Fills a folder from an archive on the network: downloads it, checks its
/// hash, and expands it. Nothing in the archive is run, and nothing is
/// written outside the folder: an entry whose path would leave it is
/// refused, and links are passed over. The folder appears whole or not at
/// all, since everything is done beside it and moved into place at the end;
/// one an earlier fetch filled is replaced so, and stays as it was where the
/// new one cannot be made.
/// </summary>
internal sealed class SourceFetcher(TranslationRunOptions options)
{
    /// <summary>
    /// The file a fetch leaves in each folder it fills, saying what from: a
    /// folder without it is somebody's own, and is never replaced.
    /// </summary>
    public const string MarkerName = ".fortrania-fetched";

    private const string ProductName = "Fortrania";

    /// <summary>Fills a folder that is not there, or replaces one an earlier fetch filled.</summary>
    /// <param name="variable">What to fill it from.</param>
    /// <param name="folder">The folder.</param>
    /// <returns>Nothing when the folder was filled, and what went wrong otherwise.</returns>
    public string? Fill(TranslationOptions.VariableOptions variable, string folder)
    {
        if (variable.Url is not { } url || variable.Sha256 is not { } expected)
        {
            return "A variable to download has to give both a url and a sha256.";
        }

        var format = DetectFormat(url);
        if (format is null)
        {
            return $"The archive {url} is of a kind that cannot be expanded: a .zip, .tar, .tar.gz, .tgz or .tar.Z can.";
        }

        if (Directory.Exists(folder) && !File.Exists(Path.Combine(folder, MarkerName)))
        {
            return $"The folder {folder} is there and was not fetched, so it is not replaced; remove it to have it fetched.";
        }

        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) ?? folder;
        Directory.CreateDirectory(parent);

        // Each fetch has a download and a folder of its own, so that two
        // builds fetching the same sources at once do not meet.
        var attempt = Guid.NewGuid().ToString("N");
        var archive = Path.Combine(parent, "." + Path.GetFileName(folder) + ".download-" + attempt);
        var partial = Path.Combine(parent, "." + Path.GetFileName(folder) + ".partial-" + attempt);
        var replaced = Path.Combine(parent, "." + Path.GetFileName(folder) + ".replaced-" + attempt);

        try
        {
            var actual = Download(url, archive);
            if (!string.Equals(actual, expected.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return $"The archive {url} has the SHA-256 hash {actual} and not {expected.Trim()}; it was not expanded.";
            }

            Directory.CreateDirectory(partial);
            using (var stream = File.OpenRead(archive))
            {
                if (ExpandInto(stream, format, partial, variable.Strip) is { } refused)
                {
                    return $"The archive {url} cannot be expanded: {refused}";
                }
            }

            File.WriteAllLines(Path.Combine(partial, MarkerName), [url.ToString(), expected.Trim()]);

            // The folder there is moved aside first, and back where the new
            // one cannot take its place.
            if (Directory.Exists(folder))
            {
                Directory.Move(folder, replaced);
            }

            try
            {
                Directory.Move(partial, folder);
            }
            catch (IOException) when (Directory.Exists(folder))
            {
                // Another fetch of the same sources finished first; its
                // folder holds the same archive, checked against the same
                // hash, and this one goes.
            }
            catch (Exception) when (Directory.Exists(replaced))
            {
                Directory.Move(replaced, folder);
                throw;
            }

            return null;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return $"The archive {url} could not be fetched: {exception.Message}";
        }
        finally
        {
            File.Delete(archive);
            foreach (var left in new[] { partial, replaced })
            {
                if (Directory.Exists(left))
                {
                    Directory.Delete(left, recursive: true);
                }
            }
        }
    }

    private static string? DetectFormat(Uri url)
    {
        var name = url.AbsolutePath.ToUpperInvariant();
        if (name.EndsWith(".ZIP", StringComparison.Ordinal))
        {
            return "zip";
        }

        if (name.EndsWith(".TAR.GZ", StringComparison.Ordinal) || name.EndsWith(".TGZ", StringComparison.Ordinal))
        {
            return "tar.gz";
        }

        // Upper case and lower are one here, so a .tar.z is taken for
        // what the compress program wrote, as a .tar.Z is.
        if (name.EndsWith(".TAR.Z", StringComparison.Ordinal))
        {
            return "tar.Z";
        }

        return name.EndsWith(".TAR", StringComparison.Ordinal) ? "tar" : null;
    }

    // Writes the archive to a file and gives the hash of what was written.
    private string Download(Uri url, string archive)
    {
        using var client = options.HttpHandler is { } handler
            ? new HttpClient(handler, disposeHandler: false)
            : new HttpClient();
        client.Timeout = options.DownloadTimeout;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(ProductName);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = client.Send(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var source = response.Content.ReadAsStream();
        using var target = File.Create(archive);
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            target.Write(buffer, 0, read);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    // Expands an archive into a folder; gives what was wrong with it, or
    // nothing.
    private static string? ExpandInto(Stream stream, string format, string folder, int strip)
    {
        if (format == "zip")
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            foreach (var entry in zip.Entries)
            {
                var isFolder = entry.FullName.EndsWith('/');
                if (ResolveTarget(entry.FullName, folder, strip, out var target) is { } refused)
                {
                    return refused;
                }

                if (target is null)
                {
                    continue;
                }

                if (isFolder)
                {
                    Directory.CreateDirectory(target);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target) ?? folder);
                entry.ExtractToFile(target, overwrite: true);
            }

            return null;
        }

        using var decompressed = format switch
        {
            "tar.gz" => new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true),
            "tar.Z" => ExpandCompressed(stream),
            _ => stream,
        };
        using var reader = new TarReader(decompressed, leaveOpen: true);
        while (reader.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.Directory or TarEntryType.RegularFile or TarEntryType.V7RegularFile))
            {
                // Links and the like could point anywhere on the machine.
                continue;
            }

            if (ResolveTarget(entry.Name, folder, strip, out var target) is { } refused)
            {
                return refused;
            }

            if (target is null)
            {
                continue;
            }

            if (entry.EntryType == TarEntryType.Directory)
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target) ?? folder);
            using var file = File.Create(target);
            entry.DataStream?.CopyTo(file);
        }

        return null;
    }

    // Where an entry of the archive goes: nowhere when stripping leaves
    // nothing of its path, and refused when its path would leave the folder.
    // What the compress program wrote is expanded whole before the
    // archive in it is read: its format has no way to be read a part at
    // a time that the platform has, and an archive of sources is small.
    private static MemoryStream ExpandCompressed(Stream stream)
    {
        var expanded = new MemoryStream();
        UnixCompressDecoder.Decompress(stream, expanded);
        expanded.Position = 0;
        return expanded;
    }

    private static string? ResolveTarget(string name, string folder, int strip, out string? target)
    {
        target = null;
        var parts = name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(part => part == ".." || part.Contains(':', StringComparison.Ordinal)) || name.StartsWith('/'))
        {
            return $"its entry '{name}' would be written outside the folder.";
        }

        if (parts.Length <= strip)
        {
            return null;
        }

        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine([folder, .. parts[strip..]]));
        if (!full.StartsWith(root, StringComparison.Ordinal))
        {
            return $"its entry '{name}' would be written outside the folder.";
        }

        target = full;
        return null;
    }
}
