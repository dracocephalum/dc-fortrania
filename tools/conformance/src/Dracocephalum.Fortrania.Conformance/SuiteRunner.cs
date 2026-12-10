using System.ComponentModel;
using Dracocephalum.Fortrania.Cli;

namespace Dracocephalum.Fortrania.Conformance;

/// <summary>
/// Runs a validation suite both ways. The suite's programs are translated
/// together, as one library whose main programs are methods, and built
/// once; each is also built by the reference compiler; and each is then
/// run both ways, in a folder of its own with its data on the keyboard,
/// and what the two print is compared. Nothing of a suite is kept in this
/// repository: it is given as a folder.
/// </summary>
internal static class SuiteRunner
{
    private const string Namespace = "Conformance.Translated";
    private const string ClassName = "Suite";
    private const string Framework = "net10.0";

    /// <summary>Runs the suite the options name.</summary>
    /// <param name="options">Where the suite is, where to work, and how the reference side is built and run.</param>
    /// <param name="output">Where what is found is written.</param>
    /// <param name="error">Where what went wrong is written.</param>
    /// <param name="timeProvider">The clock a program's limit is counted on.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns><see cref="ConformanceCommand.Agreed"/> where every program printed the same both ways, and <see cref="ConformanceCommand.Differed"/> otherwise.</returns>
    public static async Task<int> RunAsync(SuiteOptions options, TextWriter output, TextWriter error, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var sources = Directory.Exists(options.Sources) ? Directory.GetFiles(options.Sources, options.Pattern) : [];
        Array.Sort(sources, StringComparer.Ordinal);
        if (sources.Length == 0)
        {
            await error.WriteLineAsync($"The folder {options.Sources} has no file named {options.Pattern}.").ConfigureAwait(false);
            return ConformanceCommand.Differed;
        }

        if (Directory.Exists(options.Work))
        {
            Directory.Delete(options.Work, recursive: true);
        }

        var translated = Path.Combine(options.Work, "translated");
        Directory.CreateDirectory(translated);
        await output.WriteLineAsync($"Translating {sources.Length} programs.").ConfigureAwait(false);
        if (await TranslateAndBuildAsync(options, translated, error, timeProvider, cancellationToken).ConfigureAwait(false) is not { } library)
        {
            return ConformanceCommand.Differed;
        }

        var reference = Path.Combine(options.Work, "reference");
        Directory.CreateDirectory(reference);
        var outcomes = new List<ProgramOutcome>();
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileNameWithoutExtension(source);
            var built = Path.Combine(reference, OperatingSystem.IsWindows() ? name + ".exe" : name);
            ProcessOutcome compiled;
            try
            {
                compiled = await ProcessRunner.RunAsync(
                    options.Compiler, [.. options.CompilerArguments, source, "-o", built], reference, null, Timeout.InfiniteTimeSpan, timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (Win32Exception)
            {
                await error.WriteLineAsync($"The reference compiler {options.Compiler} could not be started; it is to be on the path, or named by --compiler.").ConfigureAwait(false);
                return ConformanceCommand.Differed;
            }

            if (compiled.ExitCode != 0)
            {
                outcomes.Add(new ProgramOutcome(name, false, 0, "the reference compiler refused it"));
                continue;
            }

            var data = Path.ChangeExtension(source, ".DAT");
            var input = File.Exists(data) ? data : null;
            var ran = await ProcessRunner.RunAsync(
                built, [], CreateFolder(options.Work, name, "reference"), input, options.ProgramTimeout, timeProvider, cancellationToken).ConfigureAwait(false);
            var ours = await ProcessRunner.RunAsync(
                "dotnet", [library, name], CreateFolder(options.Work, name, "translated"), input, options.ProgramTimeout, timeProvider, cancellationToken).ConfigureAwait(false);
            outcomes.Add(SuiteReport.Compare(name, ran, ours));
        }

        SuiteReport.Write(output, outcomes);
        return outcomes.TrueForAll(outcome => outcome.IsSame) ? ConformanceCommand.Agreed : ConformanceCommand.Differed;
    }

    // Each run has a folder of its own, since a program may leave files
    // where it runs, and the two ways would find each other's.
    private static string CreateFolder(string work, string program, string side) =>
        Directory.CreateDirectory(Path.Combine(work, "run", program, side)).FullName;

    // Translates the suite with the command, as a user would, writes a
    // program around the translation that runs the main program it is
    // named, and builds it. It gives the program's assembly, or nothing
    // where a step failed and said so.
    private static async Task<string?> TranslateAndBuildAsync(SuiteOptions options, string folder, TextWriter error, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var pattern = Path.Combine(options.Sources, options.Pattern).Replace('\\', '/');
        var settings = Path.Combine(folder, "suite.fortrania.json");
        await File.WriteAllTextAsync(
            settings,
            $$"""
            {
              "output": "out",
              "sources": [ { "name": "{{ClassName}}", "files": [ { "paths": [ "{{pattern}}" ] } ] } ]
            }
            """,
            cancellationToken).ConfigureAwait(false);

        using var log = new StringWriter();
        if (CommandLine.Run(["translate", "csharp", settings, "--name", Namespace], log, log, folder) != CommandLine.Done)
        {
            await error.WriteLineAsync("The suite could not be translated:").ConfigureAwait(false);
            await error.WriteLineAsync(log.ToString()).ConfigureAwait(false);
            return null;
        }

        var runtime = Path.Combine(AppContext.BaseDirectory, "Dracocephalum.Fortrania.Runtime.dll");
        await File.WriteAllTextAsync(
            Path.Combine(folder, "Translated.csproj"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>{Framework}</TargetFramework>
                <AssemblyName>{Namespace}</AssemblyName>
                <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="Dracocephalum.Fortrania.Runtime" HintPath="{runtime}" />
              </ItemGroup>
            </Project>
            """,
            cancellationToken).ConfigureAwait(false);

        // A program run on its own, as the reference compiler's build is:
        // the console for its screen and keyboard, and files of its own
        // name for the units it never opens.
        await File.WriteAllTextAsync(
            Path.Combine(folder, "Program.cs"),
            $$"""
            using System.Reflection;
            using Dracocephalum.Fortrania.Runtime;

            using var io = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]);
            using var context = new FortranContext(FortranContextOptions.Standalone, FortranHeap.Native, io);
            var library = context.GetOrCreate<{{Namespace}}.{{ClassName}}>();
            try
            {
                typeof({{Namespace}}.{{ClassName}}).GetMethod(args[0], BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes)!.Invoke(library, null);
                return 0;
            }
            catch (TargetInvocationException thrown) when (thrown.InnerException is FortranStopException stop)
            {
                return stop.ExitCode;
            }
            """,
            cancellationToken).ConfigureAwait(false);

        var built = await ProcessRunner.RunAsync(
            "dotnet", ["build", "Translated.csproj", "--configuration", "Release", "--nologo", "--verbosity", "quiet"], folder, null, Timeout.InfiniteTimeSpan, timeProvider, cancellationToken).ConfigureAwait(false);
        if (built.ExitCode != 0)
        {
            await error.WriteLineAsync("The translation could not be built:").ConfigureAwait(false);
            await error.WriteLineAsync(built.Output).ConfigureAwait(false);
            return null;
        }

        return Path.Combine(folder, "bin", "Release", Framework, Namespace + ".dll");
    }
}
