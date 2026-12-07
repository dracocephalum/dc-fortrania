namespace Dracocephalum.Fortrania.Emit;

/// <summary>One method the emitter wrote for a program unit: an entry point, or the unit itself.</summary>
/// <param name="Name">The procedure the method is, in upper case, as the program calls it.</param>
/// <param name="StackBytes">
/// The bytes the method takes from the stack for its arrays, character
/// values and shared storage, those of its statement functions included
/// and those too large for the stack left out.
/// The just-in-time compiler's own frame comes on top and is not counted.
/// </param>
/// <param name="LargeBytes">
/// The bytes of those of its arrays, character values and shared storage
/// that are each too large for the stack. They lie in the context's arena
/// where the method has a place there, and on the stack with the others
/// where it has none.
/// </param>
/// <param name="Calls">
/// The procedures of the program the method calls, its statement
/// functions' calls included, each once, in ordinal order of their names.
/// The compiler's library is the runtime's, and not among them.
/// </param>
/// <param name="CallsThroughArgument">Whether the method calls a procedure it was passed, which is whatever its caller gave it.</param>
internal sealed record EmittedMethod(string Name, long StackBytes, long LargeBytes, IReadOnlyList<EmittedCall> Calls, bool CallsThroughArgument);
