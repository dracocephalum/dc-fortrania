using Dracocephalum.Fortrania.Analysis;

namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// Writes an analysed program unit as C# source: one file that adds the
/// unit's procedures to the class the options name.
/// </summary>
internal sealed class CSharpEmitter
{
    /// <summary>The name of the method a main program becomes when the source gives it none.</summary>
    public const string MainProgramName = "MAIN";

    /// <summary>The name a block data subprogram is written under when it has none of its own, of which a program has one at most.</summary>
    public const string BlockDataName = "BLOCKDATA";

    /// <summary>The name of the class, nested in a library's, that holds a class for each module of the library.</summary>
    public const string ModulesClass = "Modules";

    /// <summary>The name of the field by which the class of a module has the library it was made with.</summary>
    public const string LibraryField = "_library";

    /// <summary>Gives the name of the field by which a library's class has the one made of a module that has procedures.</summary>
    /// <param name="module">The module's name, in upper case.</param>
    /// <returns>The name, which meets no other: a name of the language begins with a letter.</returns>
    internal static string GetModuleField(string module) => "_" + module;

    private readonly EmitOptions _options;
    private readonly Func<string, ProcedureInterface?> _findProcedure;

    /// <summary>Initializes a new instance of the <see cref="CSharpEmitter"/> class.</summary>
    /// <param name="options">What the emitted code is to be called.</param>
    /// <param name="findProcedure">
    /// Gives the procedure of this library a name is called by, or
    /// <see langword="null"/> when it defines none of that name; the
    /// libraries the options refer to are asked after it. A call is written to suit the
    /// procedure it reaches where that is known, and by its own arguments
    /// alone where it is not.
    /// </param>
    public CSharpEmitter(EmitOptions options, Func<string, ProcedureInterface?> findProcedure)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(findProcedure);

        _options = options;
        _findProcedure = findProcedure;
    }

    /// <summary>
    /// Tells whether a name is one of the procedures a program takes from
    /// its compiler's library, which the program's context supplies where
    /// the program defines none of that name.
    /// </summary>
    /// <param name="name">A procedure's name, in upper case.</param>
    /// <returns>Whether the context supplies it.</returns>
    public static bool IsSuppliedByContext(string name) => UnitEmitter.SystemProcedures.ContainsKey(name);

    /// <summary>
    /// Writes the part of the class that belongs to no program unit: how
    /// an instance is made over the context of its program, which holds
    /// what the program's libraries share. The class is complete with this
    /// file and one per program unit.
    /// </summary>
    /// <param name="region">
    /// What the library is to ask of its context for its project's working
    /// buffers, where its units were written to keep them wherever the
    /// context says; nothing where they keep them on the stack.
    /// </param>
    /// <returns>The text of a C# source file.</returns>
    public string EmitClass(LibraryRegion? region = null) => EmitClass(region, []);

    /// <summary>Gives the name of the field a class holds a common block in.</summary>
    /// <param name="block">The block's name, in upper case; empty for blank common.</param>
    /// <returns>The name, which meets no other: the name of a block is in upper case.</returns>
    internal static string GetCommonField(string block) => block.Length == 0 ? "_commonBlank" : "_common_" + block;

    /// <summary>Gives the common blocks of a library from those of its units: each block once, as large as the unit that takes the most of it.</summary>
    /// <param name="units">The units of the library, as written.</param>
    /// <returns>The blocks, in the order of their names.</returns>
    internal static IReadOnlyList<EmittedCommonBlock> GatherCommonBlocks(IEnumerable<EmittedUnit> units) =>
    [
        .. units.SelectMany(unit => unit.CommonBlocks)
            .GroupBy(block => block.Name, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new EmittedCommonBlock(group.Key, group.Max(block => block.Size))
            {
                Initializer = group.FirstOrDefault(block => block.Initializer is not null)?.Initializer,
            }),
    ];

    /// <summary>
    /// Writes the part of the class that belongs to no program unit, with
    /// the choice its constructor makes for each unit written for several
    /// platforms.
    /// </summary>
    /// <param name="region">What the library is to ask of its context for its project's local buffers; nothing where its units keep them on the stack.</param>
    /// <param name="choices">Each unit that has variants, by its name, with those other than the base in the order they are tried.</param>
    /// <param name="commonBlocks">The common blocks the units of the library name, as <see cref="GatherCommonBlocks"/> gives them; none where they name none.</param>
    /// <param name="modules">The modules of the library that have procedures, by their names: one of each is made with the library; none where it has none.</param>
    /// <returns>The text of a C# source file.</returns>
    internal string EmitClass(
        LibraryRegion? region,
        IReadOnlyList<(string Unit, IReadOnlyList<PlatformVariant> Variants)> choices,
        IReadOnlyList<EmittedCommonBlock>? commonBlocks = null,
        IReadOnlyList<string>? modules = null)
    {
        commonBlocks ??= [];
        modules ??= [];
        var name = _options.ClassName;
        var file = new CodeWriter();
        file.Line("// <auto-generated>");
        file.Line("// Written by Fortrania with the code it translated from FORTRAN 77. A change made here is lost when the source is translated again.");
        file.Line("// </auto-generated>");
        file.Blank();
        file.Line("#nullable enable");
        file.Blank();
        file.Line("using System;");
        file.Line("using System.Runtime.CompilerServices;");
        file.Line("using Dracocephalum.Fortrania.Runtime;");
        file.Blank();
        file.Line($"namespace {_options.Namespace};");
        file.Blank();
        file.Line("/// <summary>");
        file.Line("/// Code translated from FORTRAN 77. An instance is the library as one program has it:");
        file.Line("/// what the FORTRAN keeps between calls is kept per instance, in the memory of the");
        file.Line("/// program's context, and its files and units are the context's.");
        file.Line("/// </summary>");

        // FORTRAN gives a local no value until the program does, so nothing
        // here asks for one: without this, every method clears what it takes
        // from the stack on each call. On the class, it holds for every
        // method of every file of it.
        file.Line("[SkipLocalsInit]");
        file.Open($"public unsafe partial class {name} : FortranLibrary, IFortranLibrary<{name}>");
        file.Line("private readonly FortranContext _context;");
        file.Line("private readonly StateMemory _stateMemory;");
        file.Line("private readonly FortranIOContext _io;");
        if (region is not null)
        {
            file.Line($"private readonly StaticLayoutRegion {LocalBuffersPass.RegionField};");
        }

        foreach (var (unit, _) in choices)
        {
            file.Line($"private readonly int {PlatformVariant.GetChoiceField(unit)};");
        }

        foreach (var block in commonBlocks)
        {
            file.Line($"private readonly FortranCommonBlock {GetCommonField(block.Name)};");
        }

        foreach (var module in modules)
        {
            file.Line($"private readonly {ModulesClass}.{module} {GetModuleField(module)};");
        }

        // Another library of the program is given when this one is made,
        // so what a library calls into is said by its constructor and
        // found by nothing: the libraries of a program are made in the
        // order they call, and two that call each other are refused when
        // they are translated.
        foreach (var reference in _options.References)
        {
            file.Line($"private readonly {reference.QualifiedName} {reference.Accessor};");
        }

        // Those it is given, and those it reads from them.
        var given = _options.References.Where(reference => reference.ReadFrom is null).ToList();

        file.Blank();
        file.Line($"/// <summary>Initializes a new instance of the <see cref=\"{name}\"/> class as part of a program.</summary>");
        if (given.Count == 0)
        {
            file.Line("/// <param name=\"context\">What the libraries of the program share. It is disposed by whoever made it, and the instance is not to be used after that.</param>");
        }
        else
        {
            foreach (var reference in given)
            {
                file.Line($"/// <param name=\"{reference.Parameter}\">The program's library of that class, which this one calls into. Its context is this one's.</param>");
            }
        }

        file.Line("/// <remarks>");
        file.Line("/// A context makes the libraries of a program itself, each once, by its <c>GetOrCreate</c>. Whoever");
        file.Line("/// makes one here sees to it that they are made on one another: a second library of a class");
        file.Line("/// has what it keeps between calls to itself, and shares the context's files and units,");
        file.Line("/// which may be what is wanted and is checked by nothing.");
        file.Line("/// </remarks>");

        // The class every library derives from takes the context, or the
        // libraries this one is given, which it holds to one context.
        if (given.Count == 0)
        {
            file.Line($"public {name}(FortranContext context)");
            file.Open("    : base(context)");
        }
        else
        {
            file.Line($"public {name}({string.Join(", ", given.Select(reference => $"{reference.QualifiedName} {reference.Parameter}"))})");
            file.Open($"    : base({string.Join(", ", given.Select(reference => reference.Parameter))})");
            file.Line("var context = Context;");
            foreach (var reference in _options.References)
            {
                file.Line($"{reference.Accessor} = {reference.ReadFrom ?? reference.Parameter};");
            }
        }

        file.Line("_context = context;");
        file.Line("_stateMemory = context.StateMemory;");
        file.Line("_io = context.IO;");
        if (region is not null)
        {
            // Every library of a project is given the same region, as large
            // as the most any of them made so far asked for, and the context
            // lays it out after those of the projects that call in.
            var refersTo = string.Join(", ", region.RefersTo.Select(name => $"\"{name}\""));
            file.Line(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{LocalBuffersPass.RegionField} = context.StaticLayoutArena.Register(\"{region.Project}\", {region.OwnBytes}, {region.ReachBytes}, [{refersTo}], BufferPlacement.Balanced, hasLargeBuffers: {(region.HasLargeBuffers ? "true" : "false")});"));
            if (region.Frames.Count > 0)
            {
                // What its calls that take a frame need, for the context to
                // work out what its arena of frames keeps ready.
                file.Line($"context.DynamicLayoutArena.Declare([{string.Join(", ", region.Frames.Select(bytes => bytes.ToString(System.Globalization.CultureInfo.InvariantCulture)))}]);");
            }
        }

        // A common block is declared when the library is made and has no
        // storage until a procedure uses it, so that every library of the
        // program has said how much it takes of the block before the
        // block is given its size.
        foreach (var block in commonBlocks)
        {
            file.Line(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{GetCommonField(block.Name)} = context.SharedMemory.DeclareCommonBlock(\"{_options.CommonScope ?? _options.Namespace}\", \"{block.Name}\", {block.Size}, nameof({name}));"));
            if (block.Initializer is { } initializer)
            {
                file.Line($"{GetCommonField(block.Name)}.SetInitialValues(\"{name}.{initializer}\", {initializer});");
            }
        }

        if (choices.Count > 0)
        {
            // Which variant of each unit written for several platforms the
            // library runs, chosen once for its context, the most specific
            // that suits it first; zero is the base, which runs wherever
            // none does.
            foreach (var (unit, variants) in choices)
            {
                var chosen = string.Concat(variants.Select((variant, index) => string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"{variant.WriteCondition("context")} ? {index + 1} : ")));
                file.Line($"{PlatformVariant.GetChoiceField(unit)} = {chosen}0;");
            }
        }

        // A module that has procedures is made with its library, last,
        // when everything it takes from the library is there.
        foreach (var module in modules)
        {
            file.Line($"{GetModuleField(module)} = new {ModulesClass}.{module}(this);");
        }

        file.Close();
        file.Blank();
        foreach (var module in modules)
        {
            file.Line($"/// <summary>Gets the module {module} of the library as this program has it: its procedures are called on it.</summary>");
            file.Line($"public {ModulesClass}.{module} {module} => {GetModuleField(module)};");
            file.Blank();
        }

        foreach (var reference in _options.References)
        {
            file.Line($"/// <summary>Gets the library of that class this one calls into, which it was made on.</summary>");
            file.Line($"public {reference.QualifiedName} {reference.ClassName} => {reference.Accessor};");
            file.Blank();
        }

        file.Line("/// <inheritdoc/>");
        var made = given.Count == 0
            ? "context"
            : string.Join(", ", given.Select(reference => $"context.GetOrCreate<{reference.QualifiedName}>()"));
        file.Line($"static {name} IFortranLibrary<{name}>.Create(FortranContext context) => new({made});");
        file.Close();
        return file.ToString();
    }

    /// <summary>Writes the program unit <paramref name="table"/> describes.</summary>
    /// <param name="table">The names of a program unit that has passed the type check.</param>
    /// <param name="sourceFile">
    /// The file the unit was read from, which the header names without its
    /// folder; <see langword="null"/> when there is none.
    /// </param>
    /// <returns>The text of a C# source file.</returns>
    /// <exception cref="FortranUnsupportedConstructException">The unit uses something the emitter cannot translate yet.</exception>
    /// <exception cref="Analysis.FortranAnalysisException">The unit lays variables out in a way the language forbids, which shows only when their places are worked out.</exception>
    public string Emit(SymbolTable table, string? sourceFile = null) => EmitUnit(table, sourceFile).Text;

    /// <summary>
    /// Writes the program unit <paramref name="table"/> describes, and tells
    /// what each of its methods takes from the stack and which of its
    /// variables lie off their alignment.
    /// </summary>
    /// <param name="table">The names of a program unit that has passed the type check.</param>
    /// <param name="sourceFile">
    /// The file the unit was read from, which the header names without its
    /// folder; <see langword="null"/> when there is none.
    /// </param>
    /// <returns>The text, and what was learnt writing it.</returns>
    /// <exception cref="FortranUnsupportedConstructException">The unit uses something the emitter cannot translate yet.</exception>
    /// <exception cref="Analysis.FortranAnalysisException">The unit lays variables out in a way the language forbids, which shows only when their places are worked out.</exception>
    public EmittedUnit EmitUnit(SymbolTable table, string? sourceFile = null) => EmitUnit(table, sourceFile, null);

    /// <summary>Writes the program unit <paramref name="table"/> describes, as one of its variants where it is written for several platforms.</summary>
    /// <param name="table">The names of a program unit that has passed the type check.</param>
    /// <param name="sourceFile">The file the unit was read from; <see langword="null"/> when there is none.</param>
    /// <param name="variant">The variant it is, the base among them; nothing for a unit written once.</param>
    /// <returns>The text, and what was learnt writing it.</returns>
    internal EmittedUnit EmitUnit(SymbolTable table, string? sourceFile, PlatformVariant? variant)
    {
        ArgumentNullException.ThrowIfNull(table);

        return new UnitEmitter(table, _options, _findProcedure, sourceFile, variant).Emit();
    }

    /// <summary>Writes the methods of a unit's procedures that call the variant of it its library chose.</summary>
    /// <param name="baseUnit">The unit's base, as <see cref="EmitUnit(SymbolTable, string?, PlatformVariant?)"/> gave it.</param>
    /// <param name="procedures">The unit's procedures, by their FORTRAN names.</param>
    /// <param name="variants">The unit's variants other than the base, in the order they are tried.</param>
    /// <param name="takesProcedures">Whether a procedure takes another as an argument.</param>
    /// <returns>The file, as a unit.</returns>
    internal EmittedUnit EmitDispatch(EmittedUnit baseUnit, IReadOnlyList<string> procedures, IReadOnlyList<PlatformVariant> variants, Func<string, bool> takesProcedures) =>
        VariantDispatch.Write(baseUnit.File ?? throw new ArgumentException("The base was not written as a tree.", nameof(baseUnit)), procedures, variants, _options.Convention, takesProcedures);

    /// <summary>
    /// Gives the procedures of a unit that <see cref="WriteWithPlaces"/>
    /// writes as an entry and a core: each that has local buffers and a
    /// place. A call from the core of another procedure of the project calls
    /// the core, and the entry tests only for a call from outside.
    /// </summary>
    /// <param name="unit">A unit as <see cref="EmitUnit(SymbolTable, string?)"/> gave it.</param>
    /// <param name="placeOf">Where a procedure's buffers start in its project's region, by the procedure's name; nothing for one that is to keep the stack.</param>
    /// <returns>The name each is called by.</returns>
    public static IReadOnlyList<string> FindCores(EmittedUnit unit, Func<string, long?> placeOf)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(placeOf);
        return unit.File is { } file ? [.. LocalBuffersPass.FindSplit(file, placeOf).Select(split => split.Name)] : [];
    }

    /// <summary>
    /// Writes a unit again so that a context chooses where its procedures
    /// keep their local buffers: on the stack, or each at its place in
    /// the project's region of the context's arena. The class is then to
    /// be written with the region, by <see cref="EmitClass(LibraryRegion?)"/>.
    /// </summary>
    /// <param name="unit">A unit as <see cref="EmitUnit(SymbolTable, string?)"/> gave it.</param>
    /// <param name="placeOf">Where a procedure's buffers start in its project's region, by the procedure's name; nothing for one that is to keep the stack.</param>
    /// <returns>The text of a C# source file.</returns>
    /// <param name="text">
    /// The block of the unit's library, which is given the unit's character
    /// constants; the block is then to be written too, by
    /// <see cref="EmitTextBlock"/>. Nothing for a unit that is to write
    /// its constants itself.
    /// </param>
    /// <param name="keepsArrayLoops">Whether a loop that only copies or fills an array is left as the loop alone, and not given the runtime's copy or fill beside it for a long run.</param>
    /// <param name="whyOnStack">Why a procedure that has no place keeps the stack, as lines of a comment for its buffers, by the procedure's name; nothing for one that has a place, or where nothing is to be said.</param>
    /// <param name="hasCore">Whether a call, by what it calls as written, reaches a procedure of the project that <see cref="FindCores"/> gave; the core of a procedure calls the core of such a one. None does unless given.</param>
    /// <param name="isAliased">
    /// Whether an argument of an entry point, by the name the program calls
    /// it by and the argument's place counted from zero, may be the same
    /// storage as another, some call passing it so. Given, a method keeps
    /// its other scalar arguments in locals while it runs, by FORTRAN's rule
    /// that no two arguments are the same storage where one is given a
    /// value; left out, every argument stays behind its address.
    /// </param>
    /// <param name="mayReenter">
    /// Whether a call may come back into the unit of the method that makes
    /// it, by that method's name among the program's calls and the name of
    /// the procedure called. Given, a method keeps in locals the single
    /// values its unit keeps between calls, and stores and reads them
    /// around such a call; left out, each stays behind its address.
    /// </param>
    public static string WriteWithPlaces(
        EmittedUnit unit,
        Func<string, long?> placeOf,
        TextBlock? text = null,
        bool keepsArrayLoops = false,
        Func<string, IReadOnlyList<string>?>? whyOnStack = null,
        Func<string, bool>? hasCore = null,
        Func<string, int, bool>? isAliased = null,
        Func<string, string, bool>? mayReenter = null)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(placeOf);

        if (unit.File is not { } file)
        {
            return unit.Text;
        }

        // Before the constants are moved, while one is still to be seen
        // for what it is.
        file = CharacterEqualityPass.Apply(LocalBuffersPass.Apply(file, placeOf, whyOnStack ?? (_ => null), hasCore ?? (_ => false)));
        if (!keepsArrayLoops)
        {
            file = ArrayLoopPass.Apply(file);
        }

        if (isAliased is not null || mayReenter is not null)
        {
            file = ScalarLocalPass.Apply(file, isAliased, mayReenter);
        }

        return CSharpFileWriter.Write(text is null ? file : TextBlockPass.Apply(file, text));
    }

    /// <summary>
    /// Writes the part of the class that keeps the character constants of
    /// its units, for units written to reach them there by
    /// <see cref="WriteWithPlaces"/>: a file of its own, which holds
    /// nothing else.
    /// </summary>
    /// <param name="text">The block, once every unit of the library has been written with it.</param>
    /// <returns>The text of a C# source file.</returns>
    public string EmitTextBlock(TextBlock text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Literals of so many bytes each, joined when the class is
        // compiled: one literal of the whole would be one line of the
        // file, and one for each constant takes a compiler minutes to
        // join.
        const int LiteralBytes = 4096;

        var whole = text.ToString();
        var literals = Enumerable.Range(0, (whole.Length + LiteralBytes - 1) / LiteralBytes)
            .Select(index => whole.Substring(index * LiteralBytes, Math.Min(LiteralBytes, whole.Length - (index * LiteralBytes))).ToUtf8Literal())
            .ToList();

        var file = new CodeWriter();
        file.Line("// <auto-generated>");
        file.Line("// Written by Fortrania with the code it translated from FORTRAN 77. A change made here is lost when the source is translated again.");
        file.Line("// </auto-generated>");
        file.Blank();
        file.Line("#nullable enable");
        file.Blank();
        file.Line($"namespace {_options.Namespace};");
        file.Blank();
        file.Open($"public unsafe partial class {_options.ClassName}");
        file.Line("// Every character constant of the library, each once, followed by zero bytes up to a multiple");
        file.Line("// of eight. A method reaches one by where it starts, and writes the constant beside the number.");
        file.Line("//");
        file.Line("// They are kept here, and not each where it is used, for speed: a constant written as a literal");
        file.Line("// of its own costs the just-in-time compiler several calls to write in line, and a method with");
        file.Line("// hundreds of them uses up what that compiler allows one method, which leaves it slow and with a");
        file.Line("// large frame. To have each constant written where it is used instead, as the FORTRAN has it,");
        file.Line("// set \"textConstantPooling\": \"disabled\" under \"emit\" in the translation's settings and translate again.");
        file.Line($"private static readonly byte* {TextBlockPass.BlockField} = global::Dracocephalum.Fortrania.Runtime.Fortran.AddrOf(");
        for (var index = 0; index < literals.Count; index++)
        {
            file.Line("    " + literals[index] + (index == literals.Count - 1 ? ");" : " +"));
        }

        file.Close();
        return file.ToString();
    }
}
