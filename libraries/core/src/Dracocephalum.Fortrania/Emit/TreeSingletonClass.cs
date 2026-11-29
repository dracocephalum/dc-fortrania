namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// A class of which there is one instance, which the class itself makes
/// and holds, nested in a class of the library's that holds all of its
/// kind: the class of a program unit, whose instance a statement passes to
/// say which program unit it is in.
/// </summary>
/// <param name="Container">The class it is nested in, which is written in parts, one with each such class.</param>
/// <param name="Name">The class's name.</param>
/// <param name="BaseClass">The class of the runtime's it is one of.</param>
/// <param name="Instance">The name of the field that holds its instance.</param>
/// <param name="Summary">What it is, in a sentence.</param>
internal sealed record TreeSingletonClass(string Container, string Name, string BaseClass, string Instance, string Summary) : TreeMember;
