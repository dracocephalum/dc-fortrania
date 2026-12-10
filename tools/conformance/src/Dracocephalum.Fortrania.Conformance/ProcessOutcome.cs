namespace Dracocephalum.Fortrania.Conformance;

/// <summary>How a program that was started ended.</summary>
/// <param name="ExitCode">What it ended with; -1 where it was stopped for running too long.</param>
/// <param name="Output">What it wrote to its standard output.</param>
/// <param name="Error">What it wrote to its standard error.</param>
/// <param name="HasTimedOut">Whether it was stopped for running too long.</param>
internal sealed record ProcessOutcome(int ExitCode, string Output, string Error, bool HasTimedOut);
