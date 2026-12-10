using System.Diagnostics;

namespace Dracocephalum.Fortrania.Conformance;

/// <summary>Starts a program, gives it a file for its keyboard or nothing, and waits for it to end.</summary>
internal static class ProcessRunner
{
    /// <summary>Runs a program to its end.</summary>
    /// <param name="fileName">The program: a name found on the path, or a path.</param>
    /// <param name="arguments">Its arguments, each as it is to arrive.</param>
    /// <param name="workingDirectory">The folder it runs in.</param>
    /// <param name="input">The file it reads as its keyboard, or <see langword="null"/> for a keyboard that has ended.</param>
    /// <param name="timeout">How long it may run; it is stopped, with everything it started, when it runs longer.</param>
    /// <param name="timeProvider">The clock the limit is counted on.</param>
    /// <param name="cancellationToken">Stops the wait, and the program with it.</param>
    /// <returns>How it ended, and what it wrote.</returns>
    /// <exception cref="System.ComponentModel.Win32Exception">The program could not be started: it is not on the path.</exception>
    public static async Task<ProcessOutcome> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string workingDirectory,
        string? input,
        TimeSpan timeout,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{fileName} could not be started.");

        // Both are read while the program runs: one that fills either and
        // is not read waits for good.
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(await File.ReadAllTextAsync(input, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            }

            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The program ended, or closed its keyboard, before it had read
            // all it was given.
        }

        // A program of a suite may wait for a line from a keyboard nobody
        // is at; nothing else would end it.
        using var limit = new CancellationTokenSource(timeout, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        var hasTimedOut = false;
        try
        {
            await process.WaitForExitAsync(either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            cancellationToken.ThrowIfCancellationRequested();
            hasTimedOut = true;
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }

        return new ProcessOutcome(hasTimedOut ? -1 : process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false), hasTimedOut);
    }
}
