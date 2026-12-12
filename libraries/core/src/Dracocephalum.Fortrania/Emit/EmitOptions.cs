namespace Dracocephalum.Fortrania.Emit;

/// <summary>What the emitted code is to be called and how it is to present itself.</summary>
/// <param name="Namespace">The namespace of the emitted class.</param>
/// <param name="ClassName">
/// The class every program unit becomes methods of. It is emitted as a
/// partial class, one file per program unit.
/// </param>
internal sealed record EmitOptions(string Namespace, string ClassName)
{
    /// <summary>Gets the convention the emitted procedures follow; Fortrania's own unless set.</summary>
    public EmitConvention Convention { get; init; } = EmitConvention.Fortrania;

    /// <summary>
    /// Gets what the name of a common block is known within: the project
    /// of the class, whose libraries share the block of a name. Left out,
    /// it is the namespace.
    /// </summary>
    public string? CommonScope { get; init; }

    /// <summary>
    /// Gets a short name for every emitted file to call the runtime's
    /// class by, such as <c>F</c>, which gives <c>F.Assign(...)</c>. It is
    /// <see langword="null"/> unless set, and the runtime's methods are
    /// then called with no name before them, <c>Assign(...)</c>, so that
    /// what the translation adds stays small beside what was translated.
    /// Either way, where the program has a procedure emitted under the name
    /// that would be written, the runtime's method is written with the full
    /// name of its class, since the procedure would be found first.
    /// </summary>
    public string? RuntimeAlias { get; init; }

    /// <summary>
    /// Gets the diagnostics every emitted file switches off for itself, by
    /// their identifiers, such as <c>CA1707</c>; none unless set. They are
    /// added to the ones the emitter always switches off because a faithful
    /// translation raises them: a statement that cannot be reached, a
    /// variable that is set and never read, and a variable assigned to
    /// itself, all of which the source has.
    /// </summary>
    public IReadOnlyList<string> SuppressedWarnings { get; init; } = [];

    /// <summary>
    /// Gets the other libraries whose procedures this one may call; none
    /// unless set. A name this library does not define is looked for in
    /// them, in order, and a call that reaches one of them is written as a
    /// call of that library's instance in the same context.
    /// </summary>
    public IReadOnlyList<LibraryReference> References { get; init; } = [];

    /// <summary>
    /// Gets the classes the class written into stands inside, outermost
    /// first, each as the line that opens it; none for the class of a
    /// library, which stands in its namespace. A module's class stands in
    /// the class of its library and in the class that holds the modules.
    /// </summary>
    public IReadOnlyList<string> EnclosingClasses { get; init; } = [];

    /// <summary>
    /// Gets the module whose class is written into, by its name in upper
    /// case; nothing where the class is the library's own. It says how a
    /// call is written: a procedure of the same class by its name, one of
    /// the library through the library the module was made with, and one
    /// of a module through the field that holds the module.
    /// </summary>
    public string? Module { get; init; }
}
