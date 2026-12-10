using Dracocephalum.Fortrania.Conformance;

using var stopping = new CancellationTokenSource();
Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    stopping.Cancel();
};

return await ConformanceCommand.RunAsync(args, Console.Out, Console.Error, Directory.GetCurrentDirectory(), TimeProvider.System, stopping.Token);
