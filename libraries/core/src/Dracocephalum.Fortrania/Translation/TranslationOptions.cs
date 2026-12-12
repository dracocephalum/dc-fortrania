using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dracocephalum.Fortrania.Translation;

/// <summary>
/// Part of a translation, as a settings file describes it: FORTRAN
/// sources, how they are translated, and the folder they are written to.
/// It is what the settings file holds. What project the translation is
/// compiled in, and so its name, is not the settings' to say: a project
/// gives the settings files it is made of, <see cref="TranslationProject"/>.
/// </summary>
/// <remarks>
/// The settings files of one project are one translation; their sources
/// call each other freely.
/// </remarks>
public sealed class TranslationOptions
{
    /// <summary>
    /// Gets or sets the folder the settings file lies in, which every path
    /// of the settings is taken from. <see cref="Load"/> sets it; settings
    /// made otherwise are to be given one before they are translated.
    /// </summary>
    [JsonIgnore]
    public string? Folder { get; set; }

    /// <summary>Gets or sets the namespace of the classes of these sources; the project's name unless set.</summary>
    public string? Namespace { get; set; }

    /// <summary>
    /// Gets or sets the folder these sources are translated to,
    /// taken like every path of the settings from <see cref="Folder"/>. It
    /// has no default, so that nothing is written to a folder nobody named:
    /// <c>"."</c> is the folder of the settings file itself.
    /// </summary>
    public string? Output { get; set; }

    /// <summary>Gets or sets what changes the code these sources are translated to; everything as it is unless set.</summary>
    public EmitOptions Emit { get; set; } = new();

    /// <summary>
    /// Gets or sets the variables a path may name as <c>$(Name)</c>, names
    /// compared without regard to case. Their values are the last of three
    /// places a value is looked for: the local settings file beside this
    /// one comes first, then the environment. A variable may also say where
    /// to download the folder it names, when there is none.
    /// </summary>
    public IDictionary<string, VariableOptions> Variables { get; set; } = new Dictionary<string, VariableOptions>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the values the local settings file gave the variables,
    /// which come before any other. That file is read by <see cref="Load"/>
    /// and holds what belongs to one machine, where the sources are on it
    /// above all, so it is not to be shared.
    /// </summary>
    [JsonIgnore]
    public IDictionary<string, string> LocalVariables { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets or sets the FORTRAN libraries of these settings, each a class.</summary>
    public IList<SourceOptions> Sources { get; set; } = [];

    /// <summary>
    /// Gets or sets the assemblies whose plugins take part in the
    /// translation, by paths taken from this file's folder, which may name
    /// variables. A plugin named by any settings file of a run takes part in
    /// the whole of it, once however often its assembly is named.
    /// </summary>
    public IList<string> Plugins { get; set; } = [];

    /// <summary>Reads settings from a file, and the local settings file beside it where there is one.</summary>
    /// <param name="path">The settings file.</param>
    /// <returns>The settings, with <see cref="Folder"/> the file's folder.</returns>
    /// <exception cref="JsonException">The file is not settings: it is not JSON, or has a property the settings do not.</exception>
    public static TranslationOptions Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var settings = Parse(File.ReadAllText(path));
        settings.Folder = Path.GetDirectoryName(Path.GetFullPath(path));

        var local = GetLocalFile(path);
        if (File.Exists(local))
        {
            var values = JsonSerializer.Deserialize<LocalOptions>(File.ReadAllText(local), TranslationJson.Default)
                ?? throw new JsonException("The local settings are empty.");
            settings.LocalVariables = new Dictionary<string, string>(values.Variables, StringComparer.OrdinalIgnoreCase);
        }

        return settings;
    }

    /// <summary>Gives the local settings file that belongs to a settings file: the same name with <c>.local</c> before its extension.</summary>
    /// <param name="path">The settings file.</param>
    /// <returns>The local settings file, which need not exist.</returns>
    public static string GetLocalFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, Path.GetFileNameWithoutExtension(path) + ".local" + Path.GetExtension(path));
    }

    /// <summary>Reads settings from their text.</summary>
    /// <param name="json">The text of a settings file.</param>
    /// <returns>The settings, with no <see cref="Folder"/>.</returns>
    /// <exception cref="JsonException">The text is not settings: it is not JSON, or has a property the settings do not.</exception>
    public static TranslationOptions Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var settings = JsonSerializer.Deserialize<TranslationOptions>(json, TranslationJson.Default)
            ?? throw new JsonException("The settings are empty.");

        // What is read is an ordinary dictionary; names are compared
        // without regard to case.
        settings.Variables = new Dictionary<string, VariableOptions>(settings.Variables, StringComparer.OrdinalIgnoreCase);
        return settings;
    }

    /// <summary>One FORTRAN library of a project: its files, and the class they become.</summary>
    public sealed class SourceOptions
    {
        /// <summary>Gets or sets the source's name, which names the folder its translation is written to.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the class the source becomes; the source's name unless
        /// set. It may not be the name of a part of its namespace.
        /// </summary>
        public string? Class { get; set; }

        /// <summary>
        /// Gets or sets the files to translate, each entry their paths and
        /// the platform they are for: the source's own where an entry gives
        /// none, and those that stand in for some of them on one platform
        /// where it gives one.
        /// </summary>
        public IList<FileOptions> Files { get; set; } = [];

        /// <summary>
        /// Gets or sets the folders an <c>INCLUDE</c> file is looked for in,
        /// after the folder of the file that includes it.
        /// </summary>
        public IList<string> Includes { get; set; } = [];

        /// <summary>
        /// Gets or sets the names the conditions of the C preprocessor in
        /// the source's files are asked about, <c>#if</c> to
        /// <c>#endif</c>, each with the whole number it is defined as; one
        /// where only that it is defined matters. None unless set, which
        /// keeps what a file has for a build that defines nothing.
        /// </summary>
        public IDictionary<string, long> Definitions { get; set; } = new Dictionary<string, long>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Files of a source, by their paths, and the platform they are for. Files for no platform in particular are the source's own,
    /// the base. Files for one platform stand in for the base on it: each
    /// program unit of them is a variant of the unit of the same name in the
    /// base, which runs everywhere else, and the library chooses between them
    /// when it is made, from its context.
    /// </summary>
    /// <remarks>
    /// Files may give an operating system, an architecture, both or neither.
    /// Where several of a unit's variants suit one platform, the one that gives
    /// both is chosen before one that gives the system, and that before one
    /// that gives the architecture; among equals, the one given first.
    /// </remarks>
    public sealed class FileOptions
    {
        /// <summary>
        /// Gets or sets the paths of the files, each of which may name
        /// variables as <c>$(Name)</c>. Any part of one may have <c>*</c> for
        /// any run of characters and <c>?</c> for any one, and a part that is
        /// <c>**</c> stands for any number of folders, none among them; as the
        /// last part, for every file at any depth. The folder before the first
        /// part with a wildcard is the path's root.
        /// </summary>
        public IList<string> Paths { get; set; } = [];

        /// <summary>
        /// Gets or sets the files among those <see cref="Paths"/> finds that are
        /// not to be read: each a glob, as a path is, or a regular expression
        /// after <c>regex:</c>, matched against a file's path from the root of
        /// the path that found it, parts joined by <c>/</c>, without regard to
        /// case. A glob matches that whole path, and a regular expression
        /// anywhere in it. None unless set.
        /// </summary>
        public IList<string> Ignores { get; set; } = [];

        /// <summary>
        /// Gets or sets the operating system the files are for, by the name
        /// .NET gives it, <c>windows</c>, <c>linux</c> or <c>macos</c> say,
        /// compared without regard to case; any system when left
        /// <see langword="null"/>. A name .NET does not know is not refused: the
        /// variant then runs where a context is told it is on that system.
        /// </summary>
        public string? OSPlatform { get; set; }

        /// <summary>
        /// Gets or sets the processor architecture the files are for, that of
        /// the process; any when left <see langword="null"/>.
        /// </summary>
        public Architecture? ProcessArchitecture { get; set; }

        /// <summary>
        /// Gets or sets the form the files are in, fixed as FORTRAN 77 has
        /// it or free as Fortran 90 does. Left <see langword="null"/>, a
        /// file's name says: free for one that ends in <c>.f90</c>,
        /// <c>.f95</c>, <c>.f03</c>, <c>.f08</c>, <c>.f18</c> or
        /// <c>.f23</c>, whatever the case, and fixed for any other. A file
        /// one of them includes is read in the form of that file.
        /// </summary>
        public SourceForm? Form { get; set; }

        /// <summary>Gets a value indicating whether the files are the source's own, for no platform in particular.</summary>
        internal bool IsBase => OSPlatform is null && ProcessArchitecture is null;
    }

    /// <summary>
    /// A variable of the settings: a value that a path names as <c>$(Name)</c>,
    /// and where it is a folder, optionally an archive to fill it from when it
    /// is not there. In the settings file a variable that is only a value is
    /// written as a string.
    /// </summary>
    [JsonConverter(typeof(VariableOptionsConverter))]
    public sealed class VariableOptions
    {
        /// <summary>Gets or sets the value, a path taken from the settings file's folder where it is used as one.</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets an archive that fills the folder <see cref="Path"/>
        /// names when there is no such folder: a <c>.zip</c>, a <c>.tar</c>, or
        /// a <c>.tar.gz</c> or <c>.tgz</c>. It is fetched only for that path, and
        /// never where the local settings file or the environment gives the
        /// variable another value.
        /// </summary>
        public Uri? Url { get; set; }

        /// <summary>
        /// Gets or sets the SHA-256 hash of the archive, in hexadecimal. It is
        /// required with <see cref="Url"/>: an archive whose hash differs is
        /// refused, so a changed or tampered archive is never translated.
        /// </summary>
        public string? Sha256 { get; set; }

        /// <summary>Gets or sets how many leading folders of each path in the archive are dropped, as a package's own top folder is.</summary>
        public int Strip { get; set; }

        private sealed class VariableOptionsConverter : JsonConverter<VariableOptions>
        {
            public override VariableOptions? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType == JsonTokenType.String)
                {
                    return new VariableOptions { Path = reader.GetString() ?? string.Empty };
                }

                var declared = JsonSerializer.Deserialize<Declared>(ref reader, options)
                    ?? throw new JsonException("A variable is a string or an object.");
                return new VariableOptions { Path = declared.Path, Url = declared.Url, Sha256 = declared.Sha256, Strip = declared.Strip };
            }

            public override void Write(Utf8JsonWriter writer, VariableOptions value, JsonSerializerOptions options)
            {
                if (value.Url is null && value.Sha256 is null && value.Strip == 0)
                {
                    writer.WriteStringValue(value.Path);
                    return;
                }

                JsonSerializer.Serialize(writer, new Declared { Path = value.Path, Url = value.Url, Sha256 = value.Sha256, Strip = value.Strip }, options);
            }
        }

        // The object form, read without this type's converter.
        private sealed class Declared
        {
            public string Path { get; set; } = string.Empty;

            public Uri? Url { get; set; }

            public string? Sha256 { get; set; }

            public int Strip { get; set; }
        }
    }

    /// <summary>
    /// What the local settings file beside a settings file holds: values for
    /// its variables that belong to one machine and are not shared.
    /// </summary>
    public sealed class LocalOptions
    {
        /// <summary>Gets or sets the values, by variable name.</summary>
        public IDictionary<string, string> Variables { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether the character constants of a library are gathered in one
    /// block, each once.
    /// </summary>
    public enum TextConstantPooling
    {
        /// <summary>
        /// They are: a method reaches a constant by its place in the
        /// block, with the constant beside it as a note. It keeps a method
        /// with hundreds of constants fast and its frame small.
        /// </summary>
        Enabled,

        /// <summary>
        /// Each is written where it is used, as a literal of its own. The
        /// constants read as the FORTRAN does, which suits a small
        /// program, and a method with many of them is slower.
        /// </summary>
        Disabled,
    }

    /// <summary>
    /// Whether a <c>DO</c> loop that only copies one array to another,
    /// gives every element of one the same value, or looks through one
    /// for a value is given to the runtime.
    /// </summary>
    public enum ArrayLoopOptimization
    {
        /// <summary>
        /// It is: the runtime's copy, fill or search stands beside the
        /// loop and is taken where the run is long. It is several times
        /// as fast for a long array, and some lines longer at each such
        /// loop.
        /// </summary>
        Enabled,

        /// <summary>The loop is written alone.</summary>
        Disabled,
    }

    /// <summary>
    /// Whether two arguments of a procedure may be the same storage where
    /// one of them is given a value.
    /// </summary>
    public enum ArgumentAliasing
    {
        /// <summary>
        /// They may not, as FORTRAN 77 has it. A method keeps its scalar
        /// arguments in locals while it runs, as a compiler of the
        /// language may, which is faster wherever one is used in a loop.
        /// A call of the translation that is seen to break the rule has
        /// the procedure keep those arguments behind their addresses, and
        /// is listed in the run's result.
        /// </summary>
        Forbidden,

        /// <summary>
        /// They may. Every argument is read and written through its
        /// address each time, for sources that break the rule where the
        /// translator cannot see it: in calls from outside the
        /// translation.
        /// </summary>
        Allowed,
    }

    /// <summary>
    /// What changes the code a translation writes, and neither what is
    /// translated nor where. Each is named for what the translator does
    /// or what the sources may do, and its values are words; the answer
    /// of settings that give none is the first, which is the fastest.
    /// </summary>
    public sealed class EmitOptions
    {
        /// <summary>Gets or sets whether the character constants are gathered in one block; they are unless set.</summary>
        public TextConstantPooling TextConstantPooling { get; set; }

        /// <summary>
        /// Gets or sets whether a <c>DO</c> loop that only copies, fills
        /// or looks through an array is given to the runtime; it is
        /// unless set.
        /// </summary>
        public ArrayLoopOptimization ArrayLoopOptimization { get; set; }

        /// <summary>
        /// Gets or sets whether two arguments of a procedure of these
        /// sources may be the same storage where one of them is given a
        /// value; not unless set, as FORTRAN 77 has it.
        /// </summary>
        public ArgumentAliasing ArgumentAliasing { get; set; }
    }
}
