namespace Dracocephalum.Fortrania.Conformance;

/// <summary>What a run of a validation suite is told: where the suite is, where to work, and how to build and run the reference side.</summary>
internal sealed class SuiteOptions
{
    /// <summary>How long one program of a suite may run, unless the command line says otherwise.</summary>
    public static readonly TimeSpan DefaultProgramTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Gets the folder that holds the suite's programs, one main program in each file, named as its file is.</summary>
    public required string Sources { get; init; }

    /// <summary>Gets the folder everything the run makes is written under. It is emptied first.</summary>
    public required string Work { get; init; }

    /// <summary>Gets the pattern the files of the suite's programs match, by name.</summary>
    public string Pattern { get; init; } = "*.f";

    /// <summary>Gets the reference compiler: a name found on the path, or a path.</summary>
    public string Compiler { get; init; } = "gfortran";

    /// <summary>
    /// Gets what the reference compiler is given before the source: the
    /// dialect the libraries of the language's time are written in, no
    /// warnings, and no optimization, which is what the runtime's results
    /// are set against.
    /// </summary>
    public IReadOnlyList<string> CompilerArguments { get; init; } = ["-std=legacy", "-w", "-O0"];

    /// <summary>
    /// Gets how long one program may run on either side before it is
    /// stopped. A program of a suite may wait for a line from a keyboard
    /// that nobody is at, and would then never end.
    /// </summary>
    public TimeSpan ProgramTimeout { get; init; } = DefaultProgramTimeout;
}
