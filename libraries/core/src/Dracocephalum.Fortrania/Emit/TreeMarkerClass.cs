namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// A class of no members that only stands for something by its type, nested
/// in a class of the library's that holds all of its kind: the class a
/// statement names to say which program unit it is in.
/// </summary>
/// <param name="Container">The class it is nested in, which is written in parts, one with each such class.</param>
/// <param name="Name">The class's name.</param>
/// <param name="Interface">The interface of the runtime's that marks it.</param>
/// <param name="Summary">What it stands for, in a sentence.</param>
internal sealed record TreeMarkerClass(string Container, string Name, string Interface, string Summary) : TreeMember;
