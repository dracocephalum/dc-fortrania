using System.Globalization;

namespace Dracocephalum.Fortrania.Conformance;

/// <summary>
/// The command line of the tool: reads what it is asked, and runs it. It
/// ends with zero where everything agreed, one where something differed,
/// and two where it was asked what it cannot follow or could not start.
/// </summary>
internal static class ConformanceCommand
{
    /// <summary>What the tool ends with where every program agreed.</summary>
    public const int Agreed = 0;

    /// <summary>What it ends with where a program differed, or a step failed.</summary>
    public const int Differed = 1;

    /// <summary>What it ends with where the command line is not one it follows.</summary>
    public const int Misused = 2;

    private const string Usage =
        """
        Sets Fortrania against a reference compiler.

          conformance suite --sources <folder> --work <folder> [--pattern <files>]
                            [--compiler <name>] [--timeout <seconds>]
          conformance verify --suite <folder> --work <folder>

        suite translates every program in a folder as one library, builds it, builds
        each program with the reference compiler too, runs both and says which print
        the same. A program is one file with one main program, named as the file is.
        A file of that name ending in .DAT beside it is what the program reads from
        its keyboard.

          --sources   the folder that holds the suite's programs
          --work      the folder everything is made under; it is emptied first
          --pattern   the files that are programs, *.f unless given
          --compiler  the reference compiler, gfortran unless given: a name on the
                      path, or a path
          --timeout   how many seconds one program may run, 60 unless given

        verify shows that a suite kept with the tool is what its publisher handed
        out: it fetches the archive the suite's source.json names, checks its hash,
        takes the first two lines off each program whose first line is there again
        as its third, and sets every file against the one kept, byte for byte.

          --suite     the folder of the suite, which has a source.json
          --work      the folder the archive is fetched under; it is emptied first
        """;

    /// <summary>Runs what a command line asks.</summary>
    /// <param name="arguments">The command line.</param>
    /// <param name="output">Where what is found is written.</param>
    /// <param name="error">Where what went wrong is written.</param>
    /// <param name="workingDirectory">The folder a path that is not full is taken from.</param>
    /// <param name="timeProvider">The clock a program's limit is counted on.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns><see cref="Agreed"/>, <see cref="Differed"/> or <see cref="Misused"/>.</returns>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> arguments,
        TextWriter output,
        TextWriter error,
        string workingDirectory,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (arguments.Count == 0 || arguments[0] is "--help" or "-h")
        {
            await output.WriteLineAsync(Usage).ConfigureAwait(false);
            return arguments.Count == 0 ? Misused : Agreed;
        }

        if (arguments[0] == "verify")
        {
            if (TryReadVerifyOptions(arguments, workingDirectory, out var wrong) is not { } asked)
            {
                await error.WriteLineAsync(wrong).ConfigureAwait(false);
                return Misused;
            }

            return SuiteVerifier.Run(asked, output, error);
        }

        if (arguments[0] != "suite")
        {
            await error.WriteLineAsync($"'{arguments[0]}' is not a command; the commands are suite and verify.").ConfigureAwait(false);
            return Misused;
        }

        if (TryReadSuiteOptions(arguments, workingDirectory, out var mistake) is not { } options)
        {
            await error.WriteLineAsync(mistake).ConfigureAwait(false);
            return Misused;
        }

        return await SuiteRunner.RunAsync(options, output, error, timeProvider, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the options of the suite command.</summary>
    /// <param name="arguments">The command line, the command first.</param>
    /// <param name="workingDirectory">The folder a path that is not full is taken from.</param>
    /// <param name="mistake">What is wrong with the command line, where something is.</param>
    /// <returns>The options, or <see langword="null"/> where the command line cannot be followed.</returns>
    internal static SuiteOptions? TryReadSuiteOptions(IReadOnlyList<string> arguments, string workingDirectory, out string mistake)
    {
        if (TryReadValues(arguments, ["--sources", "--work", "--pattern", "--compiler", "--timeout"], out mistake) is not { } values)
        {
            return null;
        }

        if (!values.TryGetValue("--sources", out var sources) || !values.TryGetValue("--work", out var work))
        {
            mistake = "suite needs --sources, the folder of the suite's programs, and --work, a folder to make everything under.";
            return null;
        }

        var timeout = SuiteOptions.DefaultProgramTimeout;
        if (values.TryGetValue("--timeout", out var seconds))
        {
            if (!int.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out var given) || given == 0)
            {
                mistake = $"--timeout is {seconds}; it is a number of seconds, more than none.";
                return null;
            }

            timeout = TimeSpan.FromSeconds(given);
        }

        mistake = string.Empty;
        return new SuiteOptions
        {
            Sources = Path.GetFullPath(sources, workingDirectory),
            Work = Path.GetFullPath(work, workingDirectory),
            Pattern = values.GetValueOrDefault("--pattern", "*.f"),
            Compiler = values.GetValueOrDefault("--compiler", "gfortran"),
            ProgramTimeout = timeout,
        };
    }

    /// <summary>Reads the options of the verify command.</summary>
    /// <param name="arguments">The command line, the command first.</param>
    /// <param name="workingDirectory">The folder a path that is not full is taken from.</param>
    /// <param name="mistake">What is wrong with the command line, where something is.</param>
    /// <returns>The options, or <see langword="null"/> where the command line cannot be followed.</returns>
    internal static VerifyOptions? TryReadVerifyOptions(IReadOnlyList<string> arguments, string workingDirectory, out string mistake)
    {
        if (TryReadValues(arguments, ["--suite", "--work"], out mistake) is not { } values)
        {
            return null;
        }

        if (!values.TryGetValue("--suite", out var suite) || !values.TryGetValue("--work", out var work))
        {
            mistake = "verify needs --suite, the folder of a suite kept with the tool, and --work, a folder to fetch its archive under.";
            return null;
        }

        return new VerifyOptions { Suite = Path.GetFullPath(suite, workingDirectory), Work = Path.GetFullPath(work, workingDirectory) };
    }

    // The options of a command line and what each is given, or nothing
    // where one is none of the command's or is given nothing.
    private static Dictionary<string, string>? TryReadValues(IReadOnlyList<string> arguments, string[] known, out string mistake)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 1; index < arguments.Count; index += 2)
        {
            if (Array.IndexOf(known, arguments[index]) < 0)
            {
                mistake = $"'{arguments[index]}' is not an option of {arguments[0]}.";
                return null;
            }

            if (index + 1 == arguments.Count)
            {
                mistake = $"{arguments[index]} is given nothing.";
                return null;
            }

            values[arguments[index]] = arguments[index + 1];
        }

        mistake = string.Empty;
        return values;
    }
}
