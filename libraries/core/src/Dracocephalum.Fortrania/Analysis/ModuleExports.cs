using System.Collections.Frozen;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// What a module shows to the units that use it: for now its named
/// constants, which is all a module of constants has. It is what a
/// <c>USE</c> is answered from.
/// </summary>
/// <param name="Name">The module's name, in upper case.</param>
/// <param name="Owner">The class the module is written into, as the target language names it in full; nothing for a module of the language's own.</param>
/// <param name="Constants">Its constants, in the order they are declared.</param>
internal sealed record ModuleExports(string Name, string? Owner, IReadOnlyList<ModuleConstant> Constants)
{
    // The kinds the language's own module names, as the reference
    // compiler has them: the bytes of one number. Those there is no type
    // for are named all the same, since a unit may bring in a name it
    // does not use.
    private static readonly FrozenDictionary<string, ModuleExports> Intrinsic = new[]
    {
        new ModuleExports(
            "ISO_FORTRAN_ENV",
            null,
            [
                new ModuleConstant("INT8", new Constant.Integer(1)),
                new ModuleConstant("INT16", new Constant.Integer(2)),
                new ModuleConstant("INT32", new Constant.Integer(4)),
                new ModuleConstant("INT64", new Constant.Integer(8)),
                new ModuleConstant("REAL32", new Constant.Integer(4)),
                new ModuleConstant("REAL64", new Constant.Integer(8)),
                new ModuleConstant("REAL128", new Constant.Integer(16)),
                new ModuleConstant("INPUT_UNIT", new Constant.Integer(5)),
                new ModuleConstant("OUTPUT_UNIT", new Constant.Integer(6)),
                new ModuleConstant("ERROR_UNIT", new Constant.Integer(0)),
            ]),
    }.ToFrozenDictionary(module => module.Name, StringComparer.Ordinal);

    /// <summary>
    /// Gets the procedures the module shows: its own, and those it uses
    /// of other modules; none for a module of constants.
    /// </summary>
    public IReadOnlyList<ModuleProcedure> Procedures { get; init; } = [];

    /// <summary>
    /// Gets the names the module shows that stand for several procedures
    /// each: its own, and those it uses of other modules.
    /// </summary>
    public IReadOnlyList<ModuleGeneric> Generics { get; init; } = [];

    /// <summary>Gives a module of the language's own by its name, or nothing where the language has none of that name that is known here.</summary>
    /// <param name="name">The module's name, in upper case.</param>
    public static ModuleExports? FindIntrinsic(string name) => Intrinsic.GetValueOrDefault(name);
}
