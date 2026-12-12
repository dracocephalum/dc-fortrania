using Dracocephalum.Fortrania.Analysis;

namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// Another translated library whose procedures the one being emitted may
/// call, as the libraries a FORTRAN program is linked from call each other.
/// It is a class of its own, made over the same context.
/// </summary>
/// <param name="Namespace">The namespace of the other library's class.</param>
/// <param name="ClassName">The other library's class.</param>
/// <param name="FindProcedure">
/// Gives the procedure of the other library a name is called by, or
/// <see langword="null"/> when it defines none of that name.
/// </param>
internal sealed record LibraryReference(string Namespace, string ClassName, Func<string, ProcedureInterface?> FindProcedure)
{
    /// <summary>Gets the other library's class by a name that is the same from any namespace.</summary>
    public string QualifiedName => $"global::{Namespace}.{ClassName}";

    /// <summary>Gets the name of the member of an emitted class that gives the other library's instance.</summary>
    public string Accessor => AccessPath ?? "_" + ClassName;

    /// <summary>
    /// Gets how the other class's instance is reached where it is not a
    /// field named for the class: from a module to the library it was
    /// made with, and through that to another of its modules. Nothing for
    /// a library given when this one is made.
    /// </summary>
    public string? AccessPath { get; init; }

    /// <summary>Gets the name of the parameter of an emitted class's constructor that takes the other library's instance.</summary>
    public string Parameter => GetParameter(ClassName);

    /// <summary>
    /// Gets where the emitted class reads the other library from, when it
    /// is not given it: from a library it is given, which was made on the
    /// other, straight or through others. A library is given only those
    /// that none of the others it calls into reaches, so that the
    /// libraries of a program cannot be made on two of one class.
    /// </summary>
    public string? ReadFrom { get; init; }

    /// <summary>Gives the name of the constructor's parameter for a library of a class.</summary>
    /// <param name="className">The library's class.</param>
    /// <returns>The parameter's name.</returns>
    public static string GetParameter(string className) => "library" + className;
}
