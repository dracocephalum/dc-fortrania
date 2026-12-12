namespace Dracocephalum.Fortrania.Syntax;

/// <summary>One name a <c>USE</c> statement brings in: the name it has in the module, and the name the unit knows it by.</summary>
/// <param name="Local">The name in the unit that uses the module, in upper case.</param>
/// <param name="Remote">The name in the module, in upper case; the same where no other name is given.</param>
internal sealed record UseName(string Local, string Remote);
