namespace Dracocephalum.Fortrania.Syntax;

/// <summary>Where a name that a <c>USE</c> brought in comes from.</summary>
/// <param name="Module">The module's name, in upper case.</param>
/// <param name="Name">The name in the module, in upper case.</param>
/// <param name="Owner">
/// The class the module was written into, as the target language names it
/// in full; nothing for a module of the language's own, which is written
/// nowhere.
/// </param>
internal sealed record ModuleOrigin(string Module, string Name, string? Owner)
{
    /// <summary>Gives the name a procedure of a module is known by among all the procedures of a translation.</summary>
    /// <param name="module">The module's name, in upper case.</param>
    /// <param name="name">The procedure's name in the module, in upper case.</param>
    public static string Qualify(string module, string name) => module + "." + name;
}
