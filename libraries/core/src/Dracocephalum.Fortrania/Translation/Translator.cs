using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Emit;
using Dracocephalum.Fortrania.Plugins;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Translation;

/// <summary>
/// Does a whole translation as its settings describe it: reads the FORTRAN
/// of every source, checks it, and writes the C#, and where the options
/// say so a project around it. Either all of it is written or none: with an
/// error in the settings or in any source, nothing on disk is touched.
/// </summary>
public static partial class Translator
{
    /// <summary>The folder of a settings file's output that its translated sources are written to, a folder per source inside it.</summary>
    public const string GeneratedFolder = "Generated";

    /// <summary>What the name of a translated file ends in.</summary>
    public const string GeneratedExtension = ".g.cs";

    /// <summary>
    /// The file in each settings file's folder of translated sources that
    /// records what the translator wrote there, so that a file a later step
    /// has changed is left alone until what the translator would write is
    /// different.
    /// </summary>
    public const string ManifestName = ".fortrania-manifest.json";

    private const string ProjectFileExtension = ".csproj";

    /// <summary>Translates one project.</summary>
    /// <param name="project">The project, and the settings of what it is made of with the folder each lies in.</param>
    /// <returns>What was done, and what there is to say about it.</returns>
    /// <exception cref="ArgumentException">Settings do not say what folder they lie in.</exception>
    public static TranslationResult Run(TranslationProject project) => Run([project], new TranslationRunOptions());

    /// <summary>Translates one project, in the way the options say.</summary>
    /// <param name="project">The project, and the settings of what it is made of with the folder each lies in.</param>
    /// <param name="options">How this run is to go.</param>
    /// <returns>What was done, and what there is to say about it.</returns>
    /// <exception cref="ArgumentException">Settings do not say what folder they lie in.</exception>
    public static TranslationResult Run(TranslationProject project, TranslationRunOptions options) => Run([project], options);

    /// <summary>
    /// Translates several projects in one run, in the way the options say.
    /// They call into each other as they would apart: one translated with
    /// those it calls into is translated as it would be against their
    /// summaries.
    /// </summary>
    /// <param name="projects">Each project, and the settings of what it is made of with the folder each lies in.</param>
    /// <param name="options">How this run is to go.</param>
    /// <returns>What was done, and what there is to say about it.</returns>
    /// <exception cref="ArgumentException">Settings do not say what folder they lie in.</exception>
    public static TranslationResult Run(IReadOnlyList<TranslationProject> projects, TranslationRunOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new Translation(CheckFolders(projects), options).Run();
    }

    private static IReadOnlyList<TranslationProject> CheckFolders(IReadOnlyList<TranslationProject> projects)
    {
        ArgumentNullException.ThrowIfNull(projects);
        foreach (var project in projects)
        {
            ArgumentNullException.ThrowIfNull(project, nameof(projects));
            if (project.Settings.Any(settings => settings?.Folder is not { Length: > 0 }))
            {
                throw new ArgumentException("Settings to translate say what folder they lie in; Load gives them the folder of their file.", nameof(projects));
            }
        }

        return projects;
    }

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex Identifier();

    [GeneratedRegex(@"\$\(([A-Za-z_][A-Za-z0-9_.]*)\)")]
    private static partial Regex VariableReference();

    // What the translator wrote to one settings file's folder of translated
    // sources: for each source the names of its files. It is what says a
    // translation is all there, to be compiled where its sources are not.
    private sealed record Manifest(IReadOnlyDictionary<string, IReadOnlyList<string>> Sources);

    // One program unit as it was read.
    private sealed record Unit(string File, SymbolTable Table, UnitSummary Summary)
    {
        public string Name => Summary.Name ?? (Summary.Kind == UnitKind.BlockData ? CSharpEmitter.BlockDataName : CSharpEmitter.MainProgramName);

        // The platform the unit stands in for its base on, where it was read
        // from a variant's files; nothing for one of the source's own.
        public PlatformVariant? Variant { get; init; }

        // The module the unit is a procedure of, by its name; nothing for
        // a unit that stands in none. Such a unit is known by the
        // module's name and its own, and written into the module's class.
        public string? Module { get; init; }

        // The name of a procedure of the unit among all procedures of the
        // translation, from the name its file has for it.
        public string Qualify(string procedure) => Module is null ? procedure : ModuleOrigin.Qualify(Module, procedure);

        // The procedures the unit is called by: its entry points, or the
        // unit itself for a main program, which has none.
        public IReadOnlyList<string> Procedures => Summary.Kind == UnitKind.MainProgram ? [Name] : [.. Summary.EntryPoints.Select(entry => entry.Name)];
    }

    // One settings file of a project: the folder its paths are taken from,
    // and the namespace its sources are translated to.
    private sealed class Part(TranslationOptions settings, string folder, string @namespace)
    {
        public TranslationOptions Settings { get; } = settings;

        public string Folder { get; } = folder;

        public string Namespace { get; } = @namespace;
    }

    // A project that takes part in a run: one of the run's, or one a
    // reference brings. Its summary is where it is kept, or for one an
    // assembly brings the assembly; its folder, where its project file lies,
    // is that of its summary, and none for one an assembly brings.
    private sealed class Project(string name, IReadOnlyList<Part> parts, string summaryPath, string? folder)
    {
        public string Name { get; } = name;

        public IReadOnlyList<Part> Parts { get; } = parts;

        public string SummaryPath { get; } = summaryPath;

        public string? Folder { get; } = folder;

        // The namespace of its project file and its program: the options',
        // or the first settings file's, or its name.
        public string Namespace => Parts.Count > 0 ? Parts[0].Namespace : Name;

        // Every source of every settings file, in the order given.
        public IEnumerable<(Part Part, TranslationOptions.SourceOptions Settings)> Sources => Parts.SelectMany(part => part.Settings.Sources.Select(source => (part, source)));
    }

    // One source with what was read of it.
    private sealed class Source(Project project, Part part, TranslationOptions.SourceOptions settings)
    {
        public Project Project { get; } = project;

        public Part Part { get; } = part;

        public TranslationOptions.SourceOptions Settings { get; } = settings;

        // Whether the source was read from its project's summary and not
        // from its files; it is then not translated or written.
        public bool IsSummarized { get; init; }

        // The procedures of a source read from a summary, by the name each
        // is called by; empty for a source that is translated.
        public Dictionary<string, ProcedureSummary> Summarized { get; } = new(StringComparer.Ordinal);

        // The libraries a source read from a summary was made on, each by
        // its namespace and class; empty for a source that is translated,
        // whose calls say it.
        public List<string> SummarizedUses { get; } = [];

        // The namespace its class is in; one read from a summary has the
        // one the summary gives.
        public string Namespace { get; init; } = part.Namespace;

        public string ClassName { get; } = settings.Class ?? settings.Name;

        // Every unit read, the variants among them.
        public List<Unit> Units { get; } = [];

        // The variants of each unit that has them, by the unit's name, in
        // the order its library tries them, the base not among them.
        public Dictionary<string, List<Unit>> Variants { get; } = new(StringComparer.Ordinal);

        // The platform a unit is written for: the variant it is, the base
        // for a unit of the source's own that has variants, and nothing for
        // one written once.
        public PlatformVariant? FindPlatform(Unit unit) => unit.Variant ?? (Variants.ContainsKey(unit.Name) ? PlatformVariant.Base : null);

        public ProcedureCatalogue Catalogue { get; } = new();

        // The modules the source has, each with what it shows, in the
        // order they were read.
        public List<ModuleExports> Modules { get; } = [];

        // The text of each file to write, by its name.
        public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        // Each unit as it was emitted, by the name of its file, to be
        // written again once every procedure has its place.
        public Dictionary<string, EmittedUnit> Emitted { get; } = new(StringComparer.OrdinalIgnoreCase);

        // Each method written, by the name it is called by, with its unit.
        public Dictionary<string, (Unit Unit, EmittedMethod Method)> Methods { get; } = new(StringComparer.Ordinal);

        // The unit each file translates, by the file's name; a file of the
        // library's own translates none.
        public Dictionary<string, Unit> UnitOfFile { get; } = new(StringComparer.OrdinalIgnoreCase);

        // The name of a procedure among all procedures of the translation,
        // from the name a file written for the source has for it: a file
        // of a module names its procedures as the module does. A file that
        // was written for no one unit, as the one that chooses among
        // variants is, is the library's own.
        public string Qualify(string file, string procedure) =>
            UnitOfFile.TryGetValue(file, out var unit) ? unit.Qualify(procedure) : procedure;
    }

    private sealed partial class Translation(IReadOnlyList<TranslationProject> given, TranslationRunOptions options)
    {
        private readonly List<TranslationMessage> _messages = [];

        // The projects of the run, in the order they were given.
        private readonly List<Project> _given = [];
        private readonly List<Source> _sources = [];
        private readonly Dictionary<Project, List<Project>> _references = [];
        private readonly Dictionary<Project, string> _entries = [];
        private readonly Dictionary<string, IncludeFile?> _includes = new(StringComparer.Ordinal);
        private readonly List<string> _written = [];
        private readonly List<string> _fetched = [];
        private readonly List<string> _read = [];
        private readonly HashSet<string> _readOnce = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _patterns = [];

        // The form each file is in where its entry of the settings says
        // one; a file not here is in the form its name says.
        private readonly Dictionary<string, SourceForm> _forms = new(StringComparer.OrdinalIgnoreCase);

        // The units parsed and not yet looked into: the modules among
        // them are, before any unit that may use one.
        private readonly List<(Source Source, string File, PlatformVariant? Variant, ProgramUnit Unit)> _parsed = [];

        // The modules of the translation by their names, each with the
        // file it is in.
        private readonly Dictionary<string, (string File, ModuleExports Exports)> _modules = new(StringComparer.Ordinal);
        private readonly List<string> _ignored = [];
        private readonly List<string> _files = [];
        private readonly List<string> _removed = [];
        private readonly List<StackUse> _stackUse = [];
        private readonly List<UnalignedPlace> _unaligned = [];
        private readonly List<WidenedPlace> _widened = [];

        private readonly List<ITranslationPlugin> _plugins = [];
        private TranslationContext? _context;

        private bool HasErrors => _messages.Any(message => message.IsError);

        public TranslationResult Run()
        {
            _context = new TranslationContext(given, _messages);
            TakeProjects();
            CheckSettings();
            CheckVariables();
            if (!HasErrors && options.Fetch != FetchPolicy.Never)
            {
                FetchSources();
            }

            if (!HasErrors)
            {
                LoadPlugins();
            }

            Call(plugin => plugin.BeforeRead, nameof(ITranslationPlugin.BeforeRead));
            if (!HasErrors)
            {
                Read();
                ReadReferences();
            }

            Call(plugin => plugin.AfterRead, nameof(ITranslationPlugin.AfterRead));
            Call(plugin => plugin.BeforeAnalysis, nameof(ITranslationPlugin.BeforeAnalysis));
            if (!HasErrors)
            {
                CheckCalls();
                CheckLibrariesCallOneWay();
                WorkOutReferences();
                WorkOutEffects();
                WorkOutEntries();
            }

            Call(plugin => plugin.AfterAnalysis, nameof(ITranslationPlugin.AfterAnalysis));
            if (!HasErrors)
            {
                Emit();
            }

            if (!HasErrors)
            {
                WorkOutStackUse();
                WorkOutAliases();
                WriteWithPlaces();
            }

            if (!HasErrors && _plugins.Count > 0)
            {
                _context.GeneratedFiles = [.. GatherGeneratedFiles()];
                Call(plugin => plugin.BeforeWrite, nameof(ITranslationPlugin.BeforeWrite));
                TakeGeneratedFiles();
            }

            if (!HasErrors)
            {
                Write();
            }

            if (!HasErrors && _plugins.Count > 0)
            {
                _context.Result = Result();
                Call(plugin => plugin.AfterWrite, nameof(ITranslationPlugin.AfterWrite));
            }

            return Result();
        }

        private TranslationResult Result() => HasErrors
            ? new TranslationResult([.. _messages], _written, _removed, 0)
            : new TranslationResult([.. _messages], _written, _removed, _sources.Where(source => !source.IsSummarized).Sum(source => source.Units.Count))
            {
                StackUse = _stackUse,
                LocalBufferRegions = _localBufferRegions,
                UnalignedPlaces = _unaligned,
                WidenedPlaces = _widened,
                AliasedPlaces = _aliased,
                Fetched = _fetched,
                Read = _read,
                Patterns = _patterns,
                Ignored = _ignored,
                Files = _files,
            };

        // The plugins of the run: those the options give, then those of the
        // assemblies the options name and then the settings, each assembly
        // once, in the order each plugin gives. What a plugin is made from
        // is among what the run read, so that a build tells when one changed:
        // its assembly, and what says where its dependencies are.
        private void LoadPlugins()
        {
            var paths = (options.PluginAssemblies ?? []).Select(path => Path.GetFullPath(path))
                .Concat(_given.SelectMany(project => project.Parts).SelectMany(part => part.Settings.Plugins.Select(path => Path.GetFullPath(Path.Combine(part.Folder, Expand(part, path) ?? path)))))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            var found = new List<ITranslationPlugin>(options.Plugins);
            foreach (var path in paths)
            {
                foreach (var read in new[] { path, Path.ChangeExtension(path, ".deps.json") }.Where(File.Exists))
                {
                    NoteRead(read);
                }

                if (PluginLoader.Load(path, found) is { } problem)
                {
                    Error(problem);
                }
            }

            // A plugin is code the run knows nothing of, its order too.
            try
            {
                _plugins.AddRange(found.OrderBy(plugin => plugin.Order));
            }
            catch (Exception exception)
            {
                Error($"The order of a plugin cannot be read: {exception.Message}");
            }
        }

        // Calls each plugin at one point of the run, one after another, and
        // none at a point the run does not reach. A plugin is code the run
        // knows nothing of, so whatever it throws is caught here and becomes
        // an error naming it, which stops the run as one it reported would.
        private void Call(Func<ITranslationPlugin, Action<TranslationContext>> point, string name)
        {
            if (_context is null)
            {
                return;
            }

            foreach (var plugin in _plugins)
            {
                if (HasErrors)
                {
                    return;
                }

                try
                {
                    point(plugin)(_context);
                }
                catch (Exception exception)
                {
                    Error($"The plugin {plugin.GetType().FullName} failed in {name}: {exception.Message}");
                }
            }
        }

        // Every file of the translation as a plugin sees it, in the order
        // they are written.
        private IEnumerable<GeneratedFile> GatherGeneratedFiles() =>
            from project in _projects.Where(IsTranslated)
            from part in project.Parts
            from source in _sources.Where(source => source.Part == part)
            from file in source.Files
            let unit = source.UnitOfFile.GetValueOrDefault(file.Key)
            select new GeneratedFile(
                project.Name,
                source.Settings.Name,
                GetGeneratedPath(part, source, file.Key),
                unit?.Name,
                unit?.File,
                file.Value);

        // What the plugins made of each file is what is written, and what
        // its hash is taken of.
        private void TakeGeneratedFiles()
        {
            if (HasErrors || _context is null)
            {
                return;
            }

            var byPath = _context.GeneratedFiles.ToDictionary(file => file.Path, StringComparer.OrdinalIgnoreCase);
            foreach (var project in _projects.Where(IsTranslated))
            {
                foreach (var part in project.Parts)
                {
                    foreach (var source in _sources.Where(source => source.Part == part))
                    {
                        foreach (var name in source.Files.Keys.ToList())
                        {
                            source.Files[name] = byPath[GetGeneratedPath(part, source, name)].Text;
                        }
                    }
                }
            }
        }

        // Where a file of a source's translation is written.
        private static string GetGeneratedPath(Part part, Source source, string name) =>
            Path.Combine(GetGeneratedFolder(part), source.Settings.Name, name);

        // Notes a file read, once and in the order first read.
        private void NoteRead(string path)
        {
            if (_readOnce.Add(path))
            {
                _read.Add(path);
            }
        }

        private void Error(string text, string? file = null, int line = 0) => _messages.Add(new TranslationMessage(true, file, line, text));

        private void Warning(string text, string? file = null, int line = 0) => _messages.Add(new TranslationMessage(false, file, line, text));

        // Whether what a project's translation wrote is all there: its
        // summary, and in each of its settings' folders a manifest that can
        // be read and every file it lists, which for settings with no
        // sources is none. Its summary alone, which is committed with the
        // project, is not a translation to compile.
        private static bool IsAllThere(Project project) =>
            File.Exists(project.SummaryPath)
            && project.Parts.All(part => ReadManifest(GetManifestPath(part)) is { } sources
                && sources.All(source => source.Value.All(name => File.Exists(Path.Combine(GetGeneratedFolder(part), source.Key, name)))));

        // The folder a settings file's sources are translated to.
        private static string GetOutputFolder(Part part) =>
            Path.GetFullPath(Path.Combine(part.Folder, Expand(part, part.Settings.Output) ?? string.Empty));

        private static string GetGeneratedFolder(Part part) => Path.Combine(GetOutputFolder(part), GeneratedFolder);

        private static string GetManifestPath(Part part) => Path.Combine(GetGeneratedFolder(part), ManifestName);

        private static string GetProjectFile(Project project, string folder) => Path.Combine(folder, project.Name + ProjectFileExtension);

        // Whether the files around a project are written this time: when the
        // options say to scaffold and its folder has no project file yet. A
        // project file that is there is somebody's, and the project is given
        // sources and nothing else.
        private bool WillScaffold(Project project) => options.Scaffold && FindProjectFile(project) is null;

        // The project file in a project's folder; none for one an assembly
        // brings, which has no folder here.
        private static string? FindProjectFile(Project project) =>
            project.Folder is { } folder && Directory.Exists(folder) && Directory.GetFiles(folder, "*" + ProjectFileExtension) is [var first, ..]
                ? first
                : null;

        // Each project of the run, with its settings files.
        private void TakeProjects()
        {
            if (given.Count == 0)
            {
                Error("There is no project to translate.");
            }

            foreach (var project in given)
            {
                if (string.IsNullOrWhiteSpace(project.Name))
                {
                    Error("The project to translate has no name; give it the name of its assembly.");
                    continue;
                }

                var name = project.Name;
                if (project.Settings.Count == 0)
                {
                    Error($"The project {name} has no settings to translate.");
                    continue;
                }

                var parts = project.Settings
                    .Select(settings => new Part(settings, Path.GetFullPath(settings.Folder ?? string.Empty), options.Namespace ?? settings.Namespace ?? name))
                    .ToList();
                var summary = project.Summary is { } given ? Path.GetFullPath(given) : Path.Combine(parts[0].Folder, ProjectSummary.GetFileName(name));
                _given.Add(new Project(name, parts, summary, Path.GetDirectoryName(summary)));
            }
        }

        private void CheckSettings()
        {
            var classes = new HashSet<string>(StringComparer.Ordinal);
            var projects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var outputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (options.Runtime is { OmitPackageVersion: true, Package: not null } runtime)
            {
                Error($"The options give the runtime's package the version {runtime.Package} and say to write none; it is one or the other.");
            }

            foreach (var project in _given)
            {
                var name = project.Name;
                if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    Error($"A project has to have a name that can name a file; '{name}' cannot.");
                    continue;
                }

                if (!projects.Add(name))
                {
                    Error($"Two projects are named {name}.");
                }

                if (!project.Sources.Any())
                {
                    Error($"The project {name} has no sources.");
                }

                foreach (var part in project.Parts)
                {
                    var space = part.Namespace;
                    if (string.IsNullOrWhiteSpace(part.Settings.Output))
                    {
                        Error($"Settings of the project {name} name no output: say where they are written, \"output\": \".\" for the folder the settings file is in.", part.Folder);
                    }
                    else if (!outputs.TryAdd(GetOutputFolder(part), name))
                    {
                        // Each keeps a manifest of its own there.
                        Error($"Two settings files, of {outputs[GetOutputFolder(part)]} and of {name}, are both written to {GetOutputFolder(part)}; give each an output of its own.");
                    }

                    var parts = space.Split('.');
                    if (parts.Any(item => !Identifier().IsMatch(item)))
                    {
                        Error($"The namespace {space} of the project {name} is not a namespace; give it one.");
                    }

                    foreach (var source in part.Settings.Sources)
                    {
                        var className = source.Class ?? source.Name;
                        if (source.Name.Length == 0 || source.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        {
                            Error($"A source of the project {name} has to have a name that can name a folder; '{source.Name}' cannot.");
                        }
                        else if (!Identifier().IsMatch(className))
                        {
                            Error($"The source {source.Name} of the project {name} needs a class name; '{className}' is not one.");
                        }
                        else if (parts.Contains(className, StringComparer.Ordinal))
                        {
                            // C# allows it, and every use of the name then
                            // trips over it. Renaming is the user's to do.
                            Error($"The class {className} of the project {name} has the name of a part of its namespace {space}; give the source a class of another name.");
                        }
                        else if (!classes.Add(space + "." + className))
                        {
                            Error($"Two sources become the class {space}.{className}.");
                        }

                        if (source.Files.Count == 0)
                        {
                            Error($"The source {source.Name} of the project {name} names no files.");
                        }
                        else if (!source.Files.Any(files => files.IsBase))
                        {
                            Error($"The source {source.Name} of the project {name} names no files of its own, for no platform in particular.");
                        }

                        foreach (var files in source.Files)
                        {
                            if (files.Paths.Count == 0)
                            {
                                Error($"Files of the source {source.Name} of the project {name} give no paths.");
                            }

                            if (files.OSPlatform is { } system && string.IsNullOrWhiteSpace(system))
                            {
                                Error($"Files of the source {source.Name} of the project {name} have an osPlatform with no name.");
                            }

                            try
                            {
                                IgnoreRules.Parse(files.Ignores);
                            }
                            catch (ArgumentException exception)
                            {
                                Error($"An ignore of the source {source.Name} of the project {name} cannot be read: {exception.Message}");
                            }
                        }
                    }
                }
            }
        }

        // Puts in the value of each variable a path of a settings file names
        // as $(Name): from its local settings file, then the environment,
        // then its settings. A name with no value is left as it stands;
        // CheckVariables says so.
        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(path))]
        private static string? Expand(Part part, string? path) =>
            path is null ? null : VariableReference().Replace(path, match => ResolveVariable(part, match.Groups[1].Value) ?? match.Value);

        private static string? ResolveVariable(Part part, string name)
        {
            if (part.Settings.LocalVariables.TryGetValue(name, out var local))
            {
                return local;
            }

            return Environment.GetEnvironmentVariable(name) ?? (part.Settings.Variables.TryGetValue(name, out var given) ? given.Path : null);
        }

        // The variables a settings file's paths name that this run needs, so
        // that one with no value is reported once and before anything is
        // read. A project read from its summary needs its folders and none
        // of its sources.
        private HashSet<string> VariablesNamed(Project project, Part part)
        {
            var paths = new[] { part.Settings.Output }
                .Concat(part.Settings.Plugins)
                .Concat(IsTranslated(project) ? part.Settings.Sources.SelectMany(source => source.Files.SelectMany(files => files.Paths).Concat(source.Includes)) : [])
                .OfType<string>();
            return new HashSet<string>(
                paths.SelectMany(path => VariableReference().Matches(path).Select(match => match.Groups[1].Value)),
                StringComparer.OrdinalIgnoreCase);
        }

        private void CheckVariables()
        {
            foreach (var project in _given)
            {
                foreach (var part in project.Parts)
                {
                    foreach (var name in VariablesNamed(project, part).Where(name => ResolveVariable(part, name) is null))
                    {
                        Error($"The variable {name} has no value. Give it one in the local settings file, in the environment, or under variables in the settings.", part.Folder);
                    }
                }
            }
        }

        // A variable that names a folder to download is fetched when the
        // folder is not there, or on every run where the options say always,
        // and only for the path the settings give: a value from the local
        // settings file or the environment is somebody's own folder, used as
        // it is. Only what this run reads is fetched: the sources of a
        // project read from its summary are not. Two settings files that
        // name one folder fetch it once.
        private void FetchSources()
        {
            var fetcher = new SourceFetcher(options);
            foreach (var project in _given)
            {
                foreach (var part in project.Parts)
                {
                    var named = VariablesNamed(project, part);
                    foreach (var (name, variable) in part.Settings.Variables.Where(pair => pair.Value.Url is not null && named.Contains(pair.Key)))
                    {
                        if (variable.Sha256 is null)
                        {
                            Error($"The variable {name} says where to download from and not what the archive's SHA-256 hash is; it is not downloaded without one.");
                            continue;
                        }

                        if (ResolveVariable(part, name) != variable.Path)
                        {
                            continue;
                        }

                        var folder = Path.GetFullPath(Path.Combine(part.Folder, variable.Path));
                        if (_fetched.Contains(folder, StringComparer.OrdinalIgnoreCase)
                            || (Directory.Exists(folder) && options.Fetch != FetchPolicy.Always))
                        {
                            continue;
                        }

                        if (fetcher.Fill(variable, folder) is { } problem)
                        {
                            Error($"The variable {name}: {problem}");
                        }
                        else
                        {
                            _fetched.Add(folder);
                        }
                    }
                }
            }
        }

        private void Read()
        {
            var read = new List<Source>();
            foreach (var project in _given)
            {
                // Told never to fetch, a project whose sources are not here
                // is compiled as it was translated last, where that is all
                // there.
                if (options.Fetch == FetchPolicy.Never && !HasSources(project))
                {
                    if (!IsAllThere(project) || !ReadSummary(project))
                    {
                        Error($"The sources of the project {project.Name} are not on this machine, and its translation is not all there to be compiled instead; fetch them first, translating with --fetch once.");
                    }

                    continue;
                }

                _projects.Add(project);
                foreach (var (part, sourceSettings) in project.Sources)
                {
                    var source = new Source(project, part, sourceSettings);
                    _sources.Add(source);

                    // The source's own first, each file once however many of
                    // its entries find it, so that a unit's variants are read
                    // after the base they stand in for.
                    var own = new List<string>();
                    foreach (var files in sourceSettings.Files.Where(files => files.IsBase))
                    {
                        own.AddRange(FindFiles(project, part, sourceSettings, files).Where(file => !own.Contains(file, StringComparer.OrdinalIgnoreCase)));
                    }

                    foreach (var file in own)
                    {
                        Read(source, file, null);
                    }

                    foreach (var files in sourceSettings.Files.Where(files => !files.IsBase))
                    {
                        var platform = new PlatformVariant(files.OSPlatform, files.ProcessArchitecture);
                        foreach (var file in FindFiles(project, part, sourceSettings, files))
                        {
                            Read(source, file, platform);
                        }
                    }

                    read.Add(source);
                }
            }

            Analyze(read);
        }

        // The units parsed, looked into: the modules first, each after
        // those it uses, so that a unit finds the module it uses wherever
        // the two stand among the files; then the rest in the order they
        // were read.
        private void Analyze(List<Source> read)
        {
            static string GetName(ProgramUnit unit) => ((Statement.Module)unit.Header!.Statement).Name;
            static IEnumerable<string> GetUsed(ProgramUnit unit) => unit.Body
                .Select(construct => construct is Construct.Simple { Statement.Statement: Statement.Use use } ? use.ModuleName : null)
                .OfType<string>();

            var modules = _parsed.Where(parsed => parsed.Unit.Header?.Statement is Statement.Module).ToList();
            while (modules.Count > 0)
            {
                var waiting = modules.Select(module => GetName(module.Unit)).ToHashSet(StringComparer.Ordinal);
                var ready = modules.Where(module => !GetUsed(module.Unit).Any(used => used != GetName(module.Unit) && waiting.Contains(used))).ToList();
                if (ready.Count == 0)
                {
                    foreach (var module in modules)
                    {
                        Error($"The module {GetName(module.Unit)} uses a module that uses it in turn, straight or through others.", module.File);
                    }

                    break;
                }

                foreach (var module in ready)
                {
                    AnalyzeModule(module.Source, module.File, module.Variant, module.Unit);
                    modules.Remove(module);
                }
            }

            foreach (var (source, file, variant, unit) in _parsed.Where(parsed => parsed.Unit.Header?.Statement is not Statement.Module))
            {
                AnalyzeUnit(source, file, variant, unit);
            }

            foreach (var source in read)
            {
                GatherVariants(source);
            }
        }

        private void AnalyzeModule(Source source, string file, PlatformVariant? variant, ProgramUnit unit)
        {
            var name = ((Statement.Module)unit.Header!.Statement).Name;
            try
            {
                if (variant is not null)
                {
                    Error($"The module {name} is among the files of one platform; a module is the same on every platform.", file, unit.Header.Source.Line);
                    return;
                }

                if (_modules.TryGetValue(name, out var before))
                {
                    Error($"The module {name} is defined here and in {before.File}; a translation has one module of a name.", file, unit.Header.Source.Line);
                    return;
                }

                var table = SymbolTableBuilder.Build(unit, included => Include(source, file, included), FindModule);
                TypeChecker.Check(table);
                var exports = ModuleSummarizer.Summarize(table, GetQualifiedName(source), FindModule);

                if (unit.Contained.FirstOrDefault(procedure => procedure.Contained.Count > 0) is { } nesting)
                {
                    Error($"A procedure of the module {name} has procedures of its own after CONTAINS, which is not handled yet.", file, (nesting.Header ?? nesting.End).Source.Line);
                    return;
                }

                // How each procedure of the module is called is found
                // first, from its heading and its declarations alone, so
                // that each sees the others when it is looked into whole:
                // a statement that calls one of them is not read yet.
                var early = exports;
                var shown = exports.Procedures.ToList();
                foreach (var procedure in unit.Contained)
                {
                    var declared = procedure with { Body = [.. procedure.Body.Where(IsDeclaration)] };
                    var heading = SymbolTableBuilder.Build(declared, included => Include(source, file, included), wanted => wanted == name ? early : FindModule(wanted), name);
                    shown.AddRange(UnitSummarizer.Summarize(heading).EntryPoints.Select(entry =>
                        new ModuleProcedure(entry.Name, new ModuleOrigin(name, entry.Name, exports.Owner), entry)));
                }

                // A name the module gives several of its procedures, with
                // those it took from other modules: each of the procedures
                // is one the module has, and all are functions or none is.
                var generics = exports.Generics.ToList();
                foreach (var construct in unit.Body)
                {
                    if (construct is not Construct.Simple { Statement: { Statement: Statement.Interface { Name: { } generic } named } block })
                    {
                        continue;
                    }

                    var specifics = new List<ModuleProcedure>();
                    foreach (var specific in named.Procedures)
                    {
                        if (shown.FirstOrDefault(procedure => procedure.Name == specific) is not { } found)
                        {
                            Error($"The INTERFACE {generic} names {specific}, and the module {name} has no procedure of that name.", file, block.Source.Line);
                            return;
                        }

                        specifics.Add(found);
                    }

                    if (specifics.Select(specific => specific.Interface.IsFunction).Distinct().Count() > 1)
                    {
                        Error($"The INTERFACE {generic} names functions and subroutines; the procedures of one name are all of one kind.", file, block.Source.Line);
                        return;
                    }

                    generics.Add(new ModuleGeneric(generic, specifics));
                }

                exports = exports with { Procedures = shown, Generics = generics };
                _modules[name] = (file, exports);
                source.Modules.Add(exports);
                foreach (var procedure in unit.Contained)
                {
                    AnalyzeUnit(source, file, null, procedure, name);
                }
            }
            catch (FortranDiagnosticException exception)
            {
                Error(exception.Message, file);
            }
        }

        private ModuleExports? FindModule(string name) => _modules.TryGetValue(name, out var found) ? found.Exports : null;

        // Whether a statement of a unit declares, and does nothing as the
        // program runs.
        private static bool IsDeclaration(Construct construct) => construct is Construct.Simple
        {
            Statement.Statement: Statement.TypeDeclaration or Statement.Dimension or Statement.Parameter or Statement.ImplicitNone or Statement.Implicit
                or Statement.Save or Statement.External or Statement.Intrinsic or Statement.Include or Statement.Use,
        };

        // Each unit read from a variant's files stands in for the unit of its
        // name among the source's own on its platform, and has to be callable
        // as that one is: the same procedures, each with as many arguments.
        // Its library tries the most specific variant first, and of two
        // equally specific the one given first.
        private void GatherVariants(Source source)
        {
            // Two units of one name are refused where the catalogue takes
            // them, and the first stands for both here. Main programs that
            // have no name are not in the catalogue, and all go by one.
            var named = source.Units.Where(unit => unit.Variant is null).GroupBy(unit => unit.Name, StringComparer.Ordinal).ToList();
            foreach (var unnamed in named.Where(group => group.Count() > 1).SelectMany(group => group.Skip(1)).Where(unit => unit.Summary.Name is null))
            {
                Error(
                    unnamed.Summary.Kind == UnitKind.BlockData
                        ? $"The source {source.Settings.Name} has more than one block data subprogram without a name, and a program has one at most; give each a name of its own."
                        : $"The source {source.Settings.Name} has more than one main program without a name, and each would be {CSharpEmitter.MainProgramName}; give each a PROGRAM statement with a name of its own.",
                    unnamed.File);
            }

            var bases = named.ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            foreach (var group in source.Units.Where(unit => unit.Variant is not null).GroupBy(unit => unit.Name, StringComparer.Ordinal))
            {
                if (!bases.TryGetValue(group.Key, out var baseUnit))
                {
                    Error($"The source {source.Settings.Name} has a variant of {group.Key} for {group.First().Variant!.Description} and no {group.Key} of its own for every other platform.", group.First().File);
                    continue;
                }

                var variants = group.OrderBy(unit => unit.Variant!.Rank).ToList();
                var keys = new HashSet<string>(StringComparer.Ordinal) { PlatformVariant.BaseKey };
                foreach (var variant in variants)
                {
                    var platform = variant.Variant!;
                    if (!keys.Add(platform.Key))
                    {
                        Error($"The source {source.Settings.Name} has two variants of {group.Key} that are both named for {platform.Key}; give each a platform of its own.", variant.File);
                    }

                    if (!variant.Procedures.SequenceEqual(baseUnit.Procedures, StringComparer.Ordinal)
                        || variant.Summary.EntryPoints.Zip(baseUnit.Summary.EntryPoints).Any(pair => pair.First.Arguments.Count != pair.Second.Arguments.Count))
                    {
                        Error($"The variant of {group.Key} for {platform.Description} is not called as {group.Key} is: it has to have the same procedures, each with the same arguments.", variant.File);
                    }
                }

                source.Variants[group.Key] = variants;
            }
        }

        // Whether any file a project's sources name is on the machine.
        private static bool HasSources(Project project) => project.Sources
            .SelectMany(source => source.Settings.Files.SelectMany(files => files.Paths).Select(entry => Path.GetFullPath(Path.Combine(source.Part.Folder, Expand(source.Part, entry)))))
            .Any(path => Glob.Find(path).Count > 0);

        // The files one entry of a source's files finds, each path's in
        // ordinal order, less those it ignores. A path that finds nothing is
        // an error; one whose files are all ignored found what it names.
        private List<string> FindFiles(Project project, Part part, TranslationOptions.SourceOptions source, TranslationOptions.FileOptions entry)
        {
            // Read once already, by CheckSettings.
            var ignores = IgnoreRules.Parse(entry.Ignores);
            var files = new List<string>();
            foreach (var given in entry.Paths)
            {
                var path = Path.GetFullPath(Path.Combine(part.Folder, Expand(part, given)));
                if (!_patterns.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    _patterns.Add(path);
                }

                var found = Glob.Find(path);
                if (found.Count == 0)
                {
                    Error($"The source {source.Name} of the project {project.Name} names '{given}', and there is no such file.");
                }

                foreach (var (file, relative) in found)
                {
                    if (ignores.IsIgnored(relative))
                    {
                        if (!_ignored.Contains(file, StringComparer.OrdinalIgnoreCase))
                        {
                            _ignored.Add(file);
                        }
                    }
                    else if (!files.Contains(file, StringComparer.OrdinalIgnoreCase))
                    {
                        files.Add(file);
                        if (entry.Form is { } form)
                        {
                            _forms[file] = form;
                        }
                    }
                }
            }

            return files;
        }

        // A unit of a variant is not a procedure of the catalogue: callers
        // reach the unit it stands in for, whose name it has.
        private void Read(Source source, string file, PlatformVariant? variant)
        {
            NoteRead(file);
            try
            {
                using var reader = new StreamReader(file);
                foreach (var unit in SourceParser.Parse(ReadLines(reader, file, GetForm(file), source)).Units)
                {
                    _parsed.Add((source, file, variant, unit));
                }
            }
            catch (FortranDiagnosticException exception)
            {
                Error(exception.Message, file);
            }
        }

        private void AnalyzeUnit(Source source, string file, PlatformVariant? variant, ProgramUnit unit, string? module = null)
        {
            try
            {
                if (unit.Contained.Count > 0)
                {
                    Error("The program unit has procedures of its own after CONTAINS, which is not handled yet.", file, (unit.Header ?? unit.End).Source.Line);
                    return;
                }

                var table = SymbolTableBuilder.Build(unit, name => Include(source, file, name), FindModule, module);
                TypeChecker.Check(table);
                var summary = UnitSummarizer.Summarize(table);

                // A procedure of a module is known by the module's name
                // and its own, among the procedures of its source.
                if (module is not null)
                {
                    summary = summary with
                    {
                        Name = summary.Name is null ? null : ModuleOrigin.Qualify(module, summary.Name),
                        EntryPoints = [.. summary.EntryPoints.Select(entry => entry with { Name = ModuleOrigin.Qualify(module, entry.Name) })],
                    };
                }

                if (variant is null)
                {
                    // A name two files define is said with both files,
                    // and the rest of the file is still looked into.
                    if (FindDefinedBefore(source, summary) is { } twice)
                    {
                        Error(
                            $"{twice.Entry.Name} is defined here and in {twice.Unit.File}, line {twice.Other.Line}; a library has one procedure of a name.",
                            file,
                            twice.Entry.Line);
                        return;
                    }

                    source.Catalogue.Add(summary);
                }

                source.Units.Add(new Unit(file, table, summary) { Variant = variant, Module = module });
            }
            catch (FortranDiagnosticException exception)
            {
                Error(exception.Message, file);
            }
        }

        // The statements of a file. A carriage return that ended no line
        // was taken out of it, which is right for one left in a line by
        // accident and wrong for a part of the file whose lines end with
        // them where the rest's do not, so it is said.
        private SourceStatements ReadLines(TextReader reader, string file, SourceForm form, Source source)
        {
            var definitions = source.Settings.Definitions.AsReadOnly();
            var lines = form == SourceForm.Free ? FreeFormReader.Read(reader, definitions) : FixedFormReader.Read(reader, definitions);
            if (lines.StrayCarriageReturns > 0)
            {
                Warning(
                    $"A carriage return that ends no line was taken out, {lines.StrayCarriageReturns} in all: the lines of the file end otherwise.",
                    file,
                    lines.FirstStrayLine);
            }

            // What stands past column 72 is not read, which is the
            // form's rule and the number of a card where there is one;
            // a statement typed too long is cut the same, and silently.
            if (lines.CutLines > 0)
            {
                Warning(
                    $"A statement goes on past column 72, where nothing is read, in {lines.CutLines} lines of the file.",
                    file,
                    lines.FirstCutLine);
            }

            return lines;
        }

        // The entry point of a unit that a unit read before it in the
        // same source has too, with that unit and its entry point.
        private static (ProcedureInterface Entry, Unit Unit, ProcedureInterface Other)? FindDefinedBefore(Source source, UnitSummary summary)
        {
            foreach (var entry in summary.EntryPoints)
            {
                foreach (var unit in source.Units.Where(unit => unit.Variant is null))
                {
                    if (unit.Summary.EntryPoints.FirstOrDefault(other => other.Name == entry.Name) is { } other)
                    {
                        return (entry, unit, other);
                    }
                }
            }

            return null;
        }

        // An include file is looked for beside the file that includes it,
        // and then in the folders the source names.
        // The form a file is in: what its entry of the settings says, or
        // what its name does.
        private SourceForm GetForm(string file) => _forms.TryGetValue(file, out var given)
            ? given
            : Path.GetExtension(file).ToUpperInvariant() is ".F90" or ".F95" or ".F03" or ".F08" or ".F18" or ".F23"
                ? SourceForm.Free
                : SourceForm.Fixed;

        private IncludeFile? Include(Source source, string file, string name)
        {
            var folders = source.Settings.Includes
                .Select(folder => Path.GetFullPath(Path.Combine(source.Part.Folder, Expand(source.Part, folder))))
                .Prepend(Path.GetDirectoryName(file) ?? file);

            foreach (var folder in folders)
            {
                var path = Path.Combine(folder, name);
                if (_includes.TryGetValue(path, out var known))
                {
                    return known;
                }

                if (File.Exists(path))
                {
                    NoteRead(path);
                    using var reader = new StreamReader(path);
                    return _includes[path] = SourceParser.ParseInclude(ReadLines(reader, path, GetForm(file), source));
                }
            }

            return null;
        }

        private Source? FindOwner(string name) => _sources.FirstOrDefault(source => source.Catalogue.Find(name) is not null);

        // The libraries of a program may each have a procedure of one name;
        // a call reaches the one in its own source first, then one of its
        // own project, then any.
        private IEnumerable<Source> Visible(Source from) => _sources
            .Where(source => source != from)
            .OrderBy(source => source.Project == from.Project ? 0 : 1);

        // The names a source calls, or passes as procedures, that it does
        // not define itself.
        private static IEnumerable<string> ForeignNames(Source source) => source.Units
            .SelectMany(unit => unit.Summary.Calls.SelectMany(call => call.Arguments
                .Where(argument => argument.Kind == ActualArgumentKind.Procedure && argument.Name is not null)
                .Select(argument => argument.Name!)
                .Prepend(call.Name)))
            .Where(name => source.Catalogue.Find(name) is null)
            .Distinct(StringComparer.Ordinal);

        // The other sources a source reaches: for each name it does not
        // define, the first that does, in the order it looks.
        private List<Source> Used(Source source)
        {
            var owners = ForeignNames(source)
                .Select(name => Visible(source).FirstOrDefault(other => other.Catalogue.Find(name) is not null))
                .Where(owner => owner is not null)
                .ToHashSet();
            return [.. Visible(source).Where(owners.Contains)];
        }

        private static string GetQualifiedName(Source source) => source.Namespace + "." + source.ClassName;

        // The libraries a library is made on, which are those it calls
        // into: of one translated now what its calls reach, and of one read
        // from a summary what the summary says, as far as they take part.
        private List<Source> GetMadeOn(Source source) => source.IsSummarized
            ? [.. source.SummarizedUses.Select(use => _sources.FirstOrDefault(other => GetQualifiedName(other) == use)).OfType<Source>()]
            : Used(source);

        // What a library's class is told of the libraries it calls into.
        // It is given only those that none of the others reaches, and
        // reads the rest from them, each library showing those it was made
        // on: so whoever makes the libraries of a program by hand cannot
        // give two of them different libraries of one class.
        private IReadOnlyList<LibraryReference> ReferTo(Source source)
        {
            var used = Used(source);

            HashSet<Source> Reach(Source from)
            {
                var reached = new HashSet<Source>();
                var next = new Queue<Source>(GetMadeOn(from));
                while (next.TryDequeue(out var other))
                {
                    if (reached.Add(other))
                    {
                        foreach (var further in GetMadeOn(other))
                        {
                            next.Enqueue(further);
                        }
                    }
                }

                return reached;
            }

            var reach = used.ToDictionary(other => other, Reach);
            var given = used.Where(other => !used.Any(another => another != other && reach[another].Contains(other))).ToList();

            // The shortest way to a library from one that is given, by
            // the properties each library has of those it was made on.
            string? ReadFrom(Source wanted)
            {
                if (given.Contains(wanted))
                {
                    return null;
                }

                var seen = new HashSet<Source>();
                var next = new Queue<(Source Library, string Path)>(given.Select(other => (other, LibraryReference.GetParameter(other.ClassName))));
                while (next.TryDequeue(out var at))
                {
                    foreach (var further in GetMadeOn(at.Library).Where(seen.Add))
                    {
                        var path = at.Path + "." + further.ClassName;
                        if (further == wanted)
                        {
                            return path;
                        }

                        next.Enqueue((further, path));
                    }
                }

                return null;
            }

            return [.. used.Select(other => new LibraryReference(other.Namespace, other.ClassName, other.Catalogue.Find) { ReadFrom = ReadFrom(other) })];
        }

        private void CheckCalls()
        {
            foreach (var source in _sources)
            {
                ProcedureInterface? Find(string name) =>
                    source.Catalogue.Find(name) ?? Visible(source).Select(other => other.Catalogue.Find(name)).FirstOrDefault(found => found is not null);

                foreach (var unit in source.Units)
                {
                    try
                    {
                        // A unit of FORTRAN 77 that references the program's
                        // own procedure need not declare it, and where the
                        // name is a function of a later Fortran the unit was
                        // read as calling that function. Which is meant is
                        // not the translator's to guess.
                        foreach (var symbol in unit.Table.Symbols.Where(symbol => symbol is { Kind: SymbolKind.IntrinsicFunction, IsIntrinsic: false }
                            && Intrinsics.IsLaterThanFortran77(symbol.Name)
                            && Find(symbol.Name) is not null))
                        {
                            Error($"{unit.Name} references {symbol.Name}, which is a function that came after FORTRAN 77 and a procedure of the translation both; declare it EXTERNAL in {unit.Name} for the procedure, or INTRINSIC for the function.", unit.File);
                        }

                        foreach (var missing in CallChecker.Check(unit.Summary, Find).Where(name => !CSharpEmitter.IsSuppliedByContext(name)))
                        {
                            Warning($"{unit.Name} calls {missing}, which no source of the translation defines.", unit.File);
                        }
                    }
                    catch (FortranAnalysisException exception)
                    {
                        Error(exception.Message, unit.File);
                    }
                }
            }
        }

        // A library is given the libraries it calls into when it is made,
        // so two that call each other, straight or through others, could
        // neither be made first. Only sources translated now can: one read
        // from a summary was made before whatever calls it. It is asked of
        // the libraries of one project; projects that call each other are
        // refused as projects.
        private void CheckLibrariesCallOneWay()
        {
            var uses = _sources
                .Where(source => !source.IsSummarized)
                .ToDictionary(source => source, source => Used(source).Where(other => other.Project == source.Project).ToList());
            var done = new HashSet<Source>();
            var refused = new HashSet<Source>();

            bool Reaches(Source from, Source to, HashSet<Source> seen) =>
                uses.TryGetValue(from, out var next)
                && next.Any(other => other == to || (seen.Add(other) && Reaches(other, to, seen)));

            foreach (var source in uses.Keys)
            {
                foreach (var other in uses[source].Where(other => !done.Contains(other) && Reaches(other, source, [other])))
                {
                    if (refused.Add(source) | refused.Add(other))
                    {
                        Error($"The libraries {source.ClassName} and {other.ClassName} of the project {source.Project.Name} call each other, and a library is made on those it calls into; declare their sources as one library.");
                    }
                }

                done.Add(source);
            }
        }

        private void WorkOutReferences()
        {
            foreach (var project in _projects)
            {
                // A project read from its summary refers to what it did
                // when it was made.
                if (_summaries.TryGetValue(project, out var summary))
                {
                    _references[project] = [.. _projects.Where(other => summary.References.Contains(other.Name, StringComparer.Ordinal))];
                    continue;
                }

                // One made now refers to what its calls reach.
                var used = _sources
                    .Where(source => source.Project == project)
                    .SelectMany(Used)
                    .Where(owner => owner.Project != project)
                    .Select(owner => owner.Project)
                    .ToHashSet();
                _references[project] = [.. _projects.Where(used.Contains)];
            }

            // Translations cannot refer to each other in a circle: a region
            // of local buffers is laid out after those of what it refers
            // to, and a scaffold's projects could not refer to each other so.
            foreach (var project in _projects)
            {
                if (Reaches(project, project, []))
                {
                    Error($"The project {project.Name} calls into itself by way of the projects it calls into; sources that call each other both ways belong in one library of one project.");
                    break;
                }
            }
        }

        private bool Reaches(Project from, Project target, HashSet<Project> seen) =>
            _references.GetValueOrDefault(from, []).Any(next => next == target || (seen.Add(next) && Reaches(next, target, seen)));

        // A project with a main program is scaffolded as an executable, which
        // starts with one of them. That is asked only of one that is
        // scaffolded: elsewhere no Main is written, so there is nothing to
        // choose.
        private void WorkOutEntries()
        {
            foreach (var project in _projects.Where(project => IsTranslated(project) && WillScaffold(project)))
            {
                var mains = _sources
                    .Where(source => source.Project == project)
                    .SelectMany(source => source.Units.Where(unit => unit.Summary.Kind == UnitKind.MainProgram && unit.Variant is null).Select(unit => (Source: source, Unit: unit)))
                    .ToList();
                var names = string.Join(", ", mains.Select(main => main.Unit.Name));

                if (mains.Count == 0)
                {
                    continue;
                }

                if (options.Entry is { } entry)
                {
                    var chosen = mains.Where(main => string.Equals(main.Unit.Name, entry, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (chosen.Count == 1)
                    {
                        _entries[project] = StartWith(project, chosen[0].Source, chosen[0].Unit);
                    }
                    else
                    {
                        Error($"The entry {entry} is not one of the main programs of the project {project.Name}: {names}.");
                    }
                }
                else if (mains.Count == 1)
                {
                    _entries[project] = StartWith(project, mains[0].Source, mains[0].Unit);
                }
                else
                {
                    Error($"The project {project.Name} has {mains.Count} main programs, {names}; name the one its program starts with as the entry.");
                }
            }
        }

        // The call a program makes of its main program, its class named in
        // full where it lies in a namespace other than the program's.
        private static string StartWith(Project project, Source source, Unit unit) =>
            $"context.GetOrCreate<{(source.Namespace == project.Namespace ? source.ClassName : $"global::{source.Namespace}.{source.ClassName}")}>().{unit.Name}();";

        private void Emit()
        {
            var commonUses = new List<(Project Project, string Block, Unit Unit, long Size, bool HasValues)>();
            foreach (var source in _sources.Where(source => !source.IsSummarized))
            {
                var options = new EmitOptions(source.Namespace, source.ClassName)
                {
                    References = ReferTo(source),
                    CommonScope = source.Project.Name,
                };

                var emitter = new CSharpEmitter(options, source.Catalogue.Find);

                // A procedure of a module is written into the module's
                // class, which stands in the library's.
                var moduleEmitters = source.Units
                    .Select(unit => unit.Module)
                    .OfType<string>()
                    .Distinct(StringComparer.Ordinal)
                    .ToDictionary(
                        module => module,
                        module => new CSharpEmitter(
                            options with
                            {
                                ClassName = module,
                                Module = module,
                                EnclosingClasses = [$"public unsafe partial class {source.ClassName}", $"public static partial class {CSharpEmitter.ModulesClass}"],
                            },
                            source.Catalogue.Find),
                        StringComparer.Ordinal);
                var emittedUnits = new Dictionary<Unit, EmittedUnit>();
                foreach (var unit in source.Units)
                {
                    try
                    {
                        // A unit written for several platforms is a file for
                        // each, named as no unit can be, a FORTRAN name having
                        // no dot, and the file of its name calls them.
                        var platform = source.FindPlatform(unit);
                        var name = FileName(unit.Module is not null
                            ? $"{CSharpEmitter.ModulesClass}.{unit.Name}"
                            : platform is null ? unit.Name : $"{unit.Name}.{platform.Key}");
                        for (var number = 2; source.Files.ContainsKey(name); number++)
                        {
                            name = FileName(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{unit.Name}_{number}"));
                        }

                        var emitted = (unit.Module is null ? emitter : moduleEmitters[unit.Module]).EmitUnit(unit.Table, unit.File, platform);
                        if (unit.Module is not null && emitted.CommonBlocks.Count > 0)
                        {
                            Error($"{unit.Name} is a procedure of a module and names a common block, which is not handled yet.", unit.File);
                            continue;
                        }

                        source.Files[name] = emitted.Text;
                        source.Emitted[name] = emitted;
                        source.UnitOfFile[name] = unit;
                        foreach (var method in emitted.Methods)
                        {
                            source.Methods[unit.Qualify(method.Name)] = (unit, method);
                        }

                        emittedUnits[unit] = emitted;
                        commonUses.AddRange(emitted.CommonBlocks.Select(block => (source.Project, block.Name, unit, block.Size, block.Initializer is not null)));
                        _unaligned.AddRange(emitted.UnalignedVariables.Select(variable => new UnalignedPlace(
                            source.Project.Name, source.Settings.Name, unit.Name, unit.File, variable.Name, variable.Offset, variable.Alignment, variable.Line)));
                        _widened.AddRange(emitted.WidenedArguments.Select(argument => new WidenedPlace(
                            source.Project.Name, source.Settings.Name, unit.Name, unit.File, argument.Variable, argument.Procedure, argument.Argument, argument.Line)));
                        foreach (var warning in emitted.Warnings)
                        {
                            Warning(warning.Text, unit.File, warning.Line);
                        }
                    }
                    catch (FortranDiagnosticException exception)
                    {
                        Error(exception.Message, unit.File);
                    }
                }

                foreach (var (unitName, variants) in source.Variants)
                {
                    var baseUnit = source.Units.Single(unit => unit.Variant is null && unit.Name == unitName);
                    if (emittedUnits.ContainsKey(baseUnit) && variants.All(emittedUnits.ContainsKey))
                    {
                        EmitDispatch(source, emitter, emittedUnits, baseUnit, variants);
                    }
                }

                source.Files[FileName(source.ClassName)] = emitter.EmitClass(null, GetChoices(source), CSharpEmitter.GatherCommonBlocks(emittedUnits.Values), GetModulesMade(source));
                WriteModuleClasses(source, options.Convention, hasRegion: false);
            }

            // The language has a named block the same size in every unit,
            // and blank common as each unit takes it. The largest is what
            // the block is given either way, and the units that take less
            // of a named one are said, since one of them may be mistaken.
            foreach (var block in commonUses.Where(use => use.Block.Length > 0).GroupBy(use => (use.Project, use.Block)))
            {
                var givers = block.Where(use => use.HasValues).ToList();
                foreach (var second in givers.Skip(1))
                {
                    Error(
                        $"{second.Unit.Name} gives the common block {block.Key.Block} its first values, and {givers[0].Unit.Name} does too; a block has them from one block data subprogram.",
                        second.Unit.File);
                }

                var largest = block.MaxBy(use => use.Size);
                foreach (var smaller in block.Where(use => use.Size < largest.Size))
                {
                    Warning(
                        $"{smaller.Unit.Name} takes {smaller.Size} bytes of the common block {block.Key.Block}, and {largest.Unit.Name} takes {largest.Size}; the block is given the larger size.",
                        smaller.Unit.File);
                }
            }
        }

        // The file of a unit written for several platforms that has its
        // procedures' names, each calling the variant its library chose. The
        // variants are called the same way as the base, so each of their
        // methods has to have the base's parameters and result.
        private void EmitDispatch(Source source, CSharpEmitter emitter, Dictionary<Unit, EmittedUnit> emittedUnits, Unit baseUnit, List<Unit> variants)
        {
            var emittedBase = emittedUnits[baseUnit];
            foreach (var variant in variants)
            {
                foreach (var procedure in baseUnit.Procedures)
                {
                    var heading = FindHeading(emittedBase, PlatformVariant.Base.GetMethodName(procedure));
                    var other = FindHeading(emittedUnits[variant], variant.Variant!.GetMethodName(procedure));
                    if (heading is not null && other is not null
                        && (heading.ReturnType != other.ReturnType || !heading.Parameters.SequenceEqual(other.Parameters, StringComparer.Ordinal)))
                    {
                        Error(
                            $"The variant of {procedure} for {variant.Variant!.Description} is called as {other.ReturnType} {procedure}({string.Join(", ", other.Parameters)}), where {procedure} is called as {heading.ReturnType} {procedure}({string.Join(", ", heading.Parameters)}); a variant has to be called as the procedure it stands in for is.",
                            variant.File);
                    }
                }
            }

            var dispatch = emitter.EmitDispatch(
                emittedBase,
                baseUnit.Procedures,
                [.. variants.Select(variant => variant.Variant!)],
                procedure => baseUnit.Summary.EntryPoints.FirstOrDefault(entry => entry.Name == procedure)?.Arguments.Any(argument =>
                    argument.Kind is DummyArgumentKind.Function or DummyArgumentKind.Subroutine or DummyArgumentKind.Procedure) == true);
            var name = FileName(baseUnit.Name);
            source.Files[name] = dispatch.Text;
            source.Emitted[name] = dispatch;
            foreach (var method in dispatch.Methods)
            {
                source.Methods[method.Name] = (baseUnit, method);
            }
        }

        private static TreeMethod? FindHeading(EmittedUnit unit, string procedure) =>
            unit.File?.Members.OfType<TreeMethod>().FirstOrDefault(method => method.Procedure == procedure);

        // What the constructor of a source's library chooses between: each
        // unit that has variants, with them in the order they are tried.
        private static List<(string Unit, IReadOnlyList<PlatformVariant> Variants)> GetChoices(Source source) =>
        [
            .. source.Variants
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => (pair.Key, (IReadOnlyList<PlatformVariant>)[.. pair.Value.Select(unit => unit.Variant!)])),
        ];

        // Each unit again with its procedures' buffers where a context says,
        // now that every procedure has its place, and each class with what
        // it asks of its context for them.
        private void WriteWithPlaces()
        {
            // The procedures of each source that are written as an entry and
            // a core, by the names they are called by.
            var cores = _sources
                .Where(source => !source.IsSummarized)
                .ToDictionary(
                    source => source,
                    source => source.Emitted
                        .SelectMany(emitted => CSharpEmitter
                            .FindCores(emitted.Value, procedure => _places.TryGetValue((source, source.Qualify(emitted.Key, procedure)), out var place) ? place : null)
                            .Select(procedure => source.Qualify(emitted.Key, procedure)))
                        .ToHashSet(StringComparer.Ordinal));

            foreach (var source in _sources.Where(source => !source.IsSummarized))
            {
                // A call as written reaches a procedure of this source, or of
                // another of the project by the member that gives its library;
                // a library of another project is another assembly, and its
                // core not to be reached.
                bool HasCore(string file, string called)
                {
                    var dot = called.LastIndexOf('.');
                    if (dot < 0)
                    {
                        return cores[source].Contains(source.Qualify(file, called));
                    }

                    // From a module, what is not its own is reached
                    // through the library it was made with; and a module
                    // through the field of its library that holds it.
                    var accessor = called[..dot];
                    var name = called[(dot + 1)..];
                    if (accessor == CSharpEmitter.LibraryField)
                    {
                        return cores[source].Contains(name);
                    }

                    if (accessor.StartsWith(CSharpEmitter.LibraryField + ".", StringComparison.Ordinal))
                    {
                        accessor = accessor[(CSharpEmitter.LibraryField.Length + 1)..];
                    }

                    if (GetModulesMade(source).FirstOrDefault(module => CSharpEmitter.GetModuleField(module) == accessor) is { } held)
                    {
                        return cores[source].Contains(ModuleOrigin.Qualify(held, name));
                    }

                    return cores.Any(pair => pair.Key.Project == source.Project
                        && "_" + pair.Key.ClassName == accessor
                        && pair.Value.Contains(name));
                }

                // In the order of the files' names, so that a constant has
                // the same place however the units came to be read.
                var text = source.Part.Settings.Emit.TextConstantPooling == TranslationOptions.TextConstantPooling.Disabled ? null : new TextBlock();
                foreach (var (name, emitted) in source.Emitted.OrderBy(unit => unit.Key, StringComparer.Ordinal))
                {
                    // A file of a module names its procedures as the
                    // module does, and they are known by the module's
                    // name and theirs.

                    source.Files[name] = CSharpEmitter.WriteWithPlaces(
                        emitted,
                        procedure => _places.TryGetValue((source, source.Qualify(name, procedure)), out var place) ? place : null,
                        text,
                        source.Part.Settings.Emit.ArrayLoopOptimization == TranslationOptions.ArrayLoopOptimization.Disabled,
                        procedure => _whyOnStack.TryGetValue((source, source.Qualify(name, procedure)), out var why) && why.Count > 0 ? why : null,
                        called => HasCore(name, called),
                        source.Part.Settings.Emit.ArgumentAliasing == TranslationOptions.ArgumentAliasing.Allowed ? null : (entry, position) => IsAliased(source, source.Qualify(name, entry), position),
                        (caller, callee) => MayReenter(source, source.Qualify(name, caller), callee));
                }

                var region = _localBufferRegions.Single(region => region.Project == source.Project.Name);
                var (own, reach) = WorkOutExtent(source);
                var options = new EmitOptions(source.Namespace, source.ClassName)
                {
                    References = ReferTo(source),
                    CommonScope = source.Project.Name,
                };
                var emitter = new CSharpEmitter(options, source.Catalogue.Find);
                source.Files[FileName(source.ClassName)] = emitter.EmitClass(
                    new LibraryRegion(
                        region.Project,
                        own,
                        reach,
                        [.. _references.GetValueOrDefault(source.Project, []).Select(project => project.Name)],
                        region.HasLargeBuffers)
                    {
                        Frames = GetFrames(source),
                    },
                    GetChoices(source),
                    CSharpEmitter.GatherCommonBlocks(source.Emitted.Values),
                    GetModulesMade(source));
                WriteModuleClasses(source, options.Convention, hasRegion: true);

                // The constants in a file of their own beside the class's,
                // named as no unit can be, a FORTRAN name having no dot.
                if (text is { IsEmpty: false })
                {
                    source.Files[FileName(source.ClassName + ".Text")] = emitter.EmitTextBlock(text);
                }
            }
        }

        // A file named for a routine, which on some systems may not have
        // the name of a device whatever follows the name, a dot and more
        // among it.
        // The modules of a source that have procedures, and so are made
        // with their library, in the order of their names.
        private static List<string> GetModulesMade(Source source) =>
            [.. source.Units.Select(unit => unit.Module).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        // Each module is a file of its own, as each unit is.
        private static void WriteModuleClasses(Source source, EmitConvention convention, bool hasRegion)
        {
            var made = GetModulesMade(source);
            foreach (var module in source.Modules)
            {
                source.Files[FileName($"{CSharpEmitter.ModulesClass}.{module.Name}")] = ModuleClassWriter.Write(
                    source.Namespace,
                    source.ClassName,
                    module,
                    made.Contains(module.Name),
                    hasRegion,
                    made.Contains(module.Name) ? GetForwards(source, module, convention) : []);
            }
        }

        // A method for each procedure a name of the module stands for,
        // where the procedure is the module's own: one it took from another
        // module is a method of that module's class, under the name there.
        // A procedure of the same name as the one that stands for it has
        // its method already.
        private static List<GenericForward> GetForwards(Source source, ModuleExports module, EmitConvention convention)
        {
            var written = new Dictionary<string, TreeMethod>(StringComparer.Ordinal);
            foreach (var emitted in source.Emitted.Values)
            {
                if (emitted.File is not { EnclosingClasses.Count: > 0 } file || file.ClassName != module.Name)
                {
                    continue;
                }

                foreach (var method in file.Members.OfType<TreeMethod>())
                {
                    if (method is { IsPublic: true, Procedure: { } procedure })
                    {
                        written.TryAdd(procedure, method);
                    }
                }
            }

            var forwards = new List<GenericForward>();
            foreach (var generic in module.Generics.Where(generic => generic.Specifics.All(specific => specific.Origin.Module == module.Name)))
            {
                var name = convention.ProcedureName(generic.Name);
                foreach (var specific in generic.Specifics)
                {
                    if (written.TryGetValue(specific.Origin.Name, out var method) && method.Name != name)
                    {
                        forwards.Add(new GenericForward(
                            name,
                            method.Name,
                            method.ReturnType,
                            method.Parameters,
                            [.. method.MakeCallOf(method.Name).Arguments.OfType<TreeExpression.Local>().Select(argument => argument.Name)]));
                    }
                }
            }

            return forwards;
        }

        private static string FileName(string name)
        {
            string[] devices = ["CON", "PRN", "AUX", "NUL"];
            var stem = name.Split('.')[0];
            var isDevice = devices.Contains(stem, StringComparer.OrdinalIgnoreCase)
                || (stem.Length == 4 && char.IsAsciiDigit(stem[3]) && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)));
            return (isDevice ? "_" + name : name) + GeneratedExtension;
        }

        private void Write()
        {
            // What a project is, is decided before any is written: writing a
            // project file makes one that exists.
            var translated = _projects.Where(IsTranslated).ToList();
            var scaffolded = translated.Where(WillScaffold).ToHashSet();

            foreach (var project in translated)
            {
                foreach (var part in project.Parts)
                {
                    var generatedFolder = GetGeneratedFolder(part);
                    Directory.CreateDirectory(generatedFolder);

                    var manifestPath = GetManifestPath(part);
                    var after = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                    foreach (var source in _sources.Where(source => source.Part == part))
                    {
                        var generated = Path.Combine(generatedFolder, source.Settings.Name);
                        Directory.CreateDirectory(generated);

                        // A file is written where its text is not already
                        // what is there, so that one the translation does not
                        // change keeps its time and is not compiled again,
                        // and one changed by hand is put right. Line endings
                        // are not compared: a checkout may have changed them.
                        foreach (var (name, text) in source.Files)
                        {
                            var path = Path.Combine(generated, name);
                            _files.Add(path);
                            if (options.Force || !File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != text.ReplaceLineEndings("\n"))
                            {
                                File.WriteAllText(path, text);
                                _written.Add(path);
                            }
                        }

                        after[source.Settings.Name] = [.. source.Files.Keys.Order(StringComparer.Ordinal)];

                        // What an earlier translation wrote and this one does
                        // not is removed, and only that: a file that does not
                        // say it was generated is somebody's.
                        foreach (var file in Directory.GetFiles(generated, "*" + GeneratedExtension))
                        {
                            if (!source.Files.ContainsKey(Path.GetFileName(file)) && File.ReadLines(file).FirstOrDefault() == "// <auto-generated>")
                            {
                                File.Delete(file);
                                _removed.Add(file);
                            }
                        }
                    }

                    var manifest = JsonSerializer.Serialize(new Manifest(after), TranslationJson.Default).ReplaceLineEndings("\n") + "\n";
                    if (!File.Exists(manifestPath) || File.ReadAllText(manifestPath) != manifest)
                    {
                        File.WriteAllText(manifestPath, manifest);
                    }

                    _files.Add(manifestPath);
                }

                // What the projects that call into this one need of it, for a
                // run that leaves this one out: beside its project file, and
                // committed with it.
                var summaryFolder = project.Folder ?? Path.GetDirectoryName(project.SummaryPath) ?? project.SummaryPath;
                Directory.CreateDirectory(summaryFolder);
                WriteIfChanged(project.SummaryPath, SummarizeProject(project).ToJson());
                _files.Add(project.SummaryPath);

                if (scaffolded.Contains(project))
                {
                    WriteIfChanged(GetProjectFile(project, summaryFolder), ProjectFile(project, summaryFolder));
                    if (_entries.TryGetValue(project, out var entry))
                    {
                        WriteIfChanged(Path.Combine(summaryFolder, "Program.cs"), Program(project, entry));
                        _files.Add(Path.Combine(summaryFolder, "Program.cs"));
                    }
                }
            }

            // A project of the run read from its summary is still what its
            // folders hold, for a build to compile: what its manifests say
            // was written there.
            foreach (var project in _given.Where(_summaries.ContainsKey))
            {
                _files.Add(project.SummaryPath);
                foreach (var part in project.Parts.Where(part => File.Exists(GetManifestPath(part))))
                {
                    _files.Add(GetManifestPath(part));
                    foreach (var (source, names) in ReadManifest(GetManifestPath(part)) ?? [])
                    {
                        _files.AddRange(names
                            .Select(name => Path.Combine(GetGeneratedFolder(part), source, name))
                            .Where(File.Exists));
                    }
                }
            }
        }

        // The files a manifest lists, by source; nothing where there is no
        // manifest or it cannot be read, which says nothing of what was
        // written, as against one of settings with no sources, which lists
        // none.
        private static Dictionary<string, IReadOnlyList<string>>? ReadManifest(string path)
        {
            try
            {
                return File.Exists(path) && JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path), TranslationJson.Default)?.Sources is { } sources
                    ? new Dictionary<string, IReadOnlyList<string>>(sources, StringComparer.Ordinal)
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private void WriteIfChanged(string path, string text)
        {
            if (!File.Exists(path) || File.ReadAllText(path) != text)
            {
                File.WriteAllText(path, text);
                _written.Add(path);
            }
        }

        // The project file a scaffold writes: what the options say of the
        // runtime and the framework, what of the translation lies outside
        // its folder, which the SDK does not find by itself, and a reference
        // to the project of each the translation calls into that has one.
        private string ProjectFile(Project project, string folder)
        {
            string Relative(string path) => Path.GetRelativePath(folder, path).Replace('\\', '/');

            var runtimeSettings = options.Runtime;
            string runtime;
            if (runtimeSettings.Project is { } runtimeProject)
            {
                runtime = $"    <ProjectReference Include=\"{Relative(Path.GetFullPath(runtimeProject))}\" />";
            }
            else if (runtimeSettings.OmitPackageVersion)
            {
                runtime = "    <PackageReference Include=\"Dracocephalum.Fortrania.Runtime\" />";
            }
            else
            {
                runtime = $"    <PackageReference Include=\"Dracocephalum.Fortrania.Runtime\" Version=\"{runtimeSettings.Package ?? OwnVersion()}\" />";
            }

            var lines = new List<string>
            {
                "<Project Sdk=\"Microsoft.NET.Sdk\">",
                string.Empty,
                "  <PropertyGroup>",
                $"    <TargetFramework>{options.Framework}</TargetFramework>",
            };

            if (_entries.ContainsKey(project))
            {
                lines.Add("    <OutputType>Exe</OutputType>");
            }

            lines.AddRange(
            [
                $"    <RootNamespace>{project.Namespace}</RootNamespace>",
                "    <Nullable>enable</Nullable>",
                "    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>",
                "  </PropertyGroup>",
                string.Empty,
                "  <ItemGroup>",
                runtime,
            ]);

            var inside = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;
            lines.AddRange(project.Parts
                .Select(GetGeneratedFolder)
                .Where(generated => !generated.StartsWith(inside, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(generated => $"    <Compile Include=\"{Relative(generated)}/**/*{GeneratedExtension}\" />"));

            // A project an assembly brings has no folder here, and is
            // referred to by whoever passed the assembly. Any other is
            // referred to by its project file: its own, or the one a scaffold
            // writes for it in this run.
            lines.AddRange(_references[project]
                .Select(reference => FindProjectFile(reference) ?? (reference.Folder is { } other && _given.Contains(reference) ? GetProjectFile(reference, other) : null))
                .OfType<string>()
                .Select(file => $"    <ProjectReference Include=\"{Relative(file)}\" />"));
            lines.AddRange(["  </ItemGroup>", string.Empty, "</Project>", string.Empty]);
            return string.Join('\n', lines);
        }

        private static string Program(Project project, string entry) =>
            $$"""
            using Dracocephalum.Fortrania.Runtime;

            namespace {{project.Namespace}};

            /// <summary>Starts the translated program as the FORTRAN was started: with the console, its command line, and leave to run commands.</summary>
            internal static class Program
            {
                private static int Main()
                {
                    using var io = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]);
                    using var context = new FortranContext(FortranContextOptions.Standalone, FortranHeap.Native, io);
                    try
                    {
                        {{entry}}
                        return 0;
                    }
                    catch (FortranStopException stop)
                    {
                        return stop.ExitCode;
                    }
                }
            }

            """.ReplaceLineEndings("\n");

        private static string OwnVersion()
        {
            var version = typeof(Translator).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "*";
            var metadata = version.IndexOf('+', StringComparison.Ordinal);
            return metadata < 0 ? version : version[..metadata];
        }
    }
}
