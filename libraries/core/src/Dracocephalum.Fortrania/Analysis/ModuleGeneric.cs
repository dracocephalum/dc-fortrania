namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// A name a module shows that stands for several procedures, of which a
/// reference takes the one its arguments suit.
/// </summary>
/// <param name="Name">The name the module shows them under, in upper case.</param>
/// <param name="Specifics">The procedures it stands for, in the order the module names them.</param>
internal sealed record ModuleGeneric(string Name, IReadOnlyList<ModuleProcedure> Specifics);
