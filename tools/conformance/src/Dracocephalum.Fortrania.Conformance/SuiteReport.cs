using System.Globalization;

namespace Dracocephalum.Fortrania.Conformance;

/// <summary>Sets what a program printed one way against what it printed the other, and writes what a run of a suite came to.</summary>
internal static class SuiteReport
{
    /// <summary>Compares one program's two runs.</summary>
    /// <param name="name">The program's name.</param>
    /// <param name="reference">The run of the reference compiler's build.</param>
    /// <param name="translated">The run of the translation.</param>
    /// <returns>Whether they are the same, and where they first differ.</returns>
    public static ProgramOutcome Compare(string name, ProcessOutcome reference, ProcessOutcome translated)
    {
        var expected = SplitLines(reference.Output);
        var actual = SplitLines(translated.Output);
        var difference = string.Empty;
        if (reference.HasTimedOut || translated.HasTimedOut)
        {
            difference = (reference.HasTimedOut ? "the reference compiler's build" : "the translation") + " ran too long and was stopped";
        }
        else if (IsFault(reference.ExitCode))
        {
            // A reference that ended by a fault says nothing to agree
            // with, whatever the translation did: both may have failed.
            difference = string.Create(CultureInfo.InvariantCulture, $"the reference compiler's build ended by a fault, {reference.ExitCode}, and the translation with {translated.ExitCode}");
        }
        else if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
        {
            var first = Enumerable.Range(0, Math.Max(expected.Length, actual.Length))
                .First(index => index >= expected.Length || index >= actual.Length || expected[index] != actual[index]);
            difference = string.Create(CultureInfo.InvariantCulture, $"line {first + 1} of {expected.Length} is the first that differs");
        }
        else if (reference.ExitCode != translated.ExitCode)
        {
            difference = string.Create(CultureInfo.InvariantCulture, $"it ends with {translated.ExitCode}, and the reference compiler's build with {reference.ExitCode}");
        }

        return new ProgramOutcome(name, difference.Length == 0, expected.Length, difference);
    }

    /// <summary>Writes one line for each program that differs, and a line of totals.</summary>
    /// <param name="output">Where to write.</param>
    /// <param name="outcomes">The programs, in the order they were run.</param>
    public static void Write(TextWriter output, IReadOnlyList<ProgramOutcome> outcomes)
    {
        foreach (var outcome in outcomes.Where(outcome => !outcome.IsSame))
        {
            output.WriteLine($"{outcome.Name}: {outcome.Difference}.");
        }

        var same = outcomes.Count(outcome => outcome.IsSame);
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{same} of {outcomes.Count} programs print what the reference compiler's builds print, {outcomes.Where(outcome => outcome.IsSame).Sum(outcome => outcome.Lines)} lines."));
    }

    // The lines of what a program printed, whichever way its system ends
    // a line.
    // Whether a program ended by a fault of the system and not by its own
    // doing: a number no STOP gives, below none, or from 128, where the
    // systems put a program that a signal ended.
    private static bool IsFault(int exitCode) => exitCode is < 0 or >= 128;

    private static string[] SplitLines(string text) =>
        text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
}
