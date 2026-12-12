namespace Dracocephalum.Fortrania.Syntax;

/// <summary>Where a name that a <c>USE</c> brought in comes from.</summary>
/// <param name="Module">The module's name, in upper case.</param>
/// <param name="Name">The name in the module, in upper case.</param>
/// <param name="Owner">
/// The class the module was written into, as the target language names it
/// in full; nothing for a module of the language's own, which is written
/// nowhere.
/// </param>
internal sealed record ModuleOrigin(string Module, string Name, string? Owner);
