namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// Something the emitter wrote that whoever translates is to be told of:
/// what was asked was done, and is likely not what was meant.
/// </summary>
/// <param name="Line">The line of the source it is about.</param>
/// <param name="Text">What is said.</param>
internal sealed record EmittedWarning(int Line, string Text);
