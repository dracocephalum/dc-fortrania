using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Dracocephalum.Fortrania.Translation;

/// <summary>
/// What a run reported, written to a file in SARIF, the format the tools
/// around a build read: an editor shows it against the source, and a
/// build that does not translate again says it again from the file. It
/// holds every error and warning of the run, and what the run found
/// that is no warning: the calls that pass one storage as two arguments,
/// the calls that pass a 4-byte number where 8 bytes are read, and the
/// variables that lie off their alignment.
/// </summary>
/// <remarks>
/// A message has no rule yet, since the translator's messages have no
/// codes; what the run found has one of three, named for what it is,
/// which a code takes the place of when the codes are designed. How much
/// of the stack each procedure takes is a table and no finding, and is
/// not here.
/// </remarks>
public static class TranslationDiagnostics
{
    /// <summary>The rule of a call that passes one variable, or two parts of one array, as two arguments.</summary>
    public const string AliasedArgumentsRule = "aliased-arguments";

    /// <summary>The rule of a variable that lies off its type's alignment.</summary>
    public const string UnalignedVariableRule = "unaligned-variable";

    /// <summary>The rule of a call that passes a 4-byte number where an 8-byte one is taken.</summary>
    public const string WidenedArgumentRule = "widened-argument";

    private const string Schema = "https://json.schemastore.org/sarif-2.1.0.json";
    private const string SarifVersion = "2.1.0";
    private const string ToolName = "Fortrania";
    private const string ToolAddress = "https://github.com/dracocephalum/dc-fortrania";

    private static readonly (string Id, string Description)[] Rules =
    [
        (AliasedArgumentsRule, "A call passes one variable, or two parts of one array, as two arguments of a procedure that gives one of them a value, which FORTRAN 77 forbids."),
        (UnalignedVariableRule, "EQUIVALENCE places a variable at a byte its type is not aligned on, which some processors cannot read there."),
        (WidenedArgumentRule, "A call passes a variable of a 4-byte type where the procedure takes a DOUBLE PRECISION argument, which may then be read off a multiple of 8."),
    ];

    /// <summary>Writes what a run reported to a file, over whatever was there, making its folder where there is none.</summary>
    /// <param name="result">What the run did.</param>
    /// <param name="path">The file to write.</param>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be written.</exception>
    public static void Write(TranslationResult result, string path)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrEmpty(path);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        using var stream = File.Create(path);
        Write(result, stream);
    }

    /// <summary>Writes what a run reported to a stream, which is left open.</summary>
    /// <param name="result">What the run did.</param>
    /// <param name="stream">The stream to write to.</param>
    public static void Write(TranslationResult result, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(stream);
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = TranslationJson.Default.Encoder });
        writer.WriteStartObject();
        writer.WriteString("$schema", Schema);
        writer.WriteString("version", SarifVersion);
        writer.WriteStartArray("runs");
        writer.WriteStartObject();
        WriteTool(writer);
        writer.WriteStartArray("results");
        foreach (var message in result.Messages)
        {
            WriteResult(writer, null, message.IsError ? "error" : "warning", message.Text, message.File, message.Line);
        }

        // A call that is warned of is in the messages already, at its
        // file and line, and is not said twice.
        var warned = result.Messages.Where(message => message.File is not null).Select(message => (message.File, message.Line)).ToHashSet();
        foreach (var place in result.AliasedPlaces.Where(place => !warned.Contains((place.File, place.Line))))
        {
            var text = string.Create(
                CultureInfo.InvariantCulture,
                $"{place.Unit} passes {place.Variable} as arguments {place.FirstArgument} and {place.SecondArgument} of {place.Procedure}, which may give one of them a value. FORTRAN 77 forbids it; the two arguments of {place.Procedure} are left behind their addresses.");
            WriteResult(writer, AliasedArgumentsRule, "note", text, place.File, place.Line);
        }

        foreach (var place in result.UnalignedPlaces)
        {
            var text = string.Create(
                CultureInfo.InvariantCulture,
                $"{place.Variable} of {place.Unit} begins at byte {place.Offset} of the storage it shares, which is no multiple of {place.Alignment}, its type's alignment.");
            WriteResult(writer, UnalignedVariableRule, "note", text, place.File, place.Line);
        }

        foreach (var place in result.WidenedPlaces)
        {
            var text = string.Create(
                CultureInfo.InvariantCulture,
                $"{place.Unit} passes {place.Variable}, of a 4-byte type, as argument {place.Argument} of {place.Procedure}, which takes a DOUBLE PRECISION; it may then be read off a multiple of 8.");
            WriteResult(writer, WidenedArgumentRule, "note", text, place.File, place.Line);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>
    /// Reads the errors and warnings a file of diagnostics holds, in the
    /// order they were written: what the run that wrote it said. What that
    /// run found that is no warning is not among them.
    /// </summary>
    /// <param name="path">A file <see cref="Write(TranslationResult, string)"/> wrote.</param>
    /// <returns>The messages, each with the file and line it had.</returns>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="JsonException">The file is not one of diagnostics.</exception>
    public static IReadOnlyList<TranslationMessage> ReadMessages(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        var messages = new List<TranslationMessage>();
        try
        {
            foreach (var run in document.RootElement.GetProperty("runs").EnumerateArray())
            {
                foreach (var result in run.GetProperty("results").EnumerateArray())
                {
                    var level = result.GetProperty("level").GetString();
                    if (level is not ("error" or "warning"))
                    {
                        continue;
                    }

                    string? file = null;
                    var line = 0;
                    if (result.TryGetProperty("locations", out var locations) && locations.GetArrayLength() > 0)
                    {
                        var place = locations[0].GetProperty("physicalLocation");
                        file = ToPath(place.GetProperty("artifactLocation").GetProperty("uri").GetString());
                        line = place.TryGetProperty("region", out var region) ? region.GetProperty("startLine").GetInt32() : 0;
                    }

                    messages.Add(new TranslationMessage(level == "error", file, line, result.GetProperty("message").GetProperty("text").GetString() ?? string.Empty));
                }
            }
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException)
        {
            throw new JsonException($"The file is not one of diagnostics: {exception.Message}", exception);
        }

        return messages;
    }

    private static void WriteTool(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("tool");
        writer.WriteStartObject("driver");
        writer.WriteString("name", ToolName);
        writer.WriteString("version", GetVersion());
        writer.WriteString("informationUri", ToolAddress);
        writer.WriteStartArray("rules");
        foreach (var (id, description) in Rules)
        {
            writer.WriteStartObject();
            writer.WriteString("id", id);
            writer.WriteStartObject("shortDescription");
            writer.WriteString("text", description);
            writer.WriteEndObject();
            writer.WriteStartObject("defaultConfiguration");
            writer.WriteString("level", "note");
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    // One result: its rule where it has one, its level and its text, and
    // where it is, a file and a line where the run knows them. A message
    // about the settings as a whole is of no file.
    private static void WriteResult(Utf8JsonWriter writer, string? rule, string level, string text, string? file, int line)
    {
        writer.WriteStartObject();
        if (rule is not null)
        {
            writer.WriteString("ruleId", rule);
        }

        writer.WriteString("level", level);
        writer.WriteStartObject("message");
        writer.WriteString("text", text);
        writer.WriteEndObject();
        if (file is not null)
        {
            writer.WriteStartArray("locations");
            writer.WriteStartObject();
            writer.WriteStartObject("physicalLocation");
            writer.WriteStartObject("artifactLocation");
            writer.WriteString("uri", ToAddress(file));
            writer.WriteEndObject();
            if (line > 0)
            {
                writer.WriteStartObject("region");
                writer.WriteNumber("startLine", line);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    // A file as SARIF names one: an address, of a full path where the
    // path is full, and the path as it stands otherwise.
    private static string ToAddress(string file) =>
        Path.IsPathFullyQualified(file) ? new Uri(file).AbsoluteUri : file.Replace('\\', '/');

    // The file an address stands for: the path of one that says a file
    // of this machine, and the address as it stands otherwise.
    private static string? ToPath(string? address) =>
        address is not null && Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : address;

    private static string GetVersion()
    {
        var version = typeof(TranslationDiagnostics).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var metadata = version.IndexOf('+', StringComparison.Ordinal);
        return metadata < 0 ? version : version[..metadata];
    }
}
