using System.Globalization;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Reads a program unit, and the include files it names, into a
/// <see cref="SymbolTable"/>: what it declares about each name, and what
/// each name turns out to stand for once every use of it has been seen.
/// </summary>
internal static partial class SymbolTableBuilder
{
    // Include files may name include files; this many deep is a loop.
    private const int MaximumIncludeDepth = 16;

    /// <summary>Builds the symbol table of <paramref name="unit"/>.</summary>
    /// <param name="unit">A program unit.</param>
    /// <param name="resolveInclude">
    /// Finds an include file by the name written in the <c>INCLUDE</c>
    /// statement, and returns <see langword="null"/> when there is none.
    /// </param>
    /// <returns>The unit's names.</returns>
    /// <exception cref="FortranAnalysisException">
    /// The declarations contradict each other or stand where they may not, a
    /// name is used against what it is or has no type where it needs one, an
    /// include file is not found, or a construct is not supported yet.
    /// </exception>
    public static SymbolTable Build(ProgramUnit unit, Func<string, IncludeFile?> resolveInclude) => Build(unit, resolveInclude, _ => null);

    /// <summary>Builds the symbol table of <paramref name="unit"/>, which may use modules.</summary>
    /// <param name="unit">A program unit.</param>
    /// <param name="resolveInclude">
    /// Finds an include file by the name written in the <c>INCLUDE</c>
    /// statement, and returns <see langword="null"/> when there is none.
    /// </param>
    /// <param name="resolveModule">Finds a module by its name, in upper case, and returns <see langword="null"/> when no source has one.</param>
    /// <returns>The unit's names.</returns>
    /// <exception cref="FortranAnalysisException">As for the other, or a module the unit uses is not known or has not what is asked of it.</exception>
    public static SymbolTable Build(ProgramUnit unit, Func<string, IncludeFile?> resolveInclude, Func<string, ModuleExports?> resolveModule) =>
        Build(unit, resolveInclude, resolveModule, null);

    /// <summary>Builds the symbol table of <paramref name="unit"/>, which may be a procedure of a module and sees what the module has.</summary>
    /// <param name="unit">A program unit.</param>
    /// <param name="resolveInclude">
    /// Finds an include file by the name written in the <c>INCLUDE</c>
    /// statement, and returns <see langword="null"/> when there is none.
    /// </param>
    /// <param name="resolveModule">Finds a module by its name, in upper case, and returns <see langword="null"/> when no source has one.</param>
    /// <param name="host">The module the unit is a procedure of, in upper case; nothing for a unit that stands in none.</param>
    /// <returns>The unit's names.</returns>
    /// <exception cref="FortranAnalysisException">As for the others.</exception>
    public static SymbolTable Build(ProgramUnit unit, Func<string, IncludeFile?> resolveInclude, Func<string, ModuleExports?> resolveModule, string? host)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(resolveModule);
        ArgumentNullException.ThrowIfNull(resolveInclude);

        // Kinds are written as the types they name before the names of
        // the unit are gathered, since what type a name has is among what
        // is gathered.
        // What a USE brings in is declared first of all: a kind is often a
        // constant of a module.
        var table = new Builder(resolveInclude).Build(KindLowering.Lower(UseLowering.Lower(unit, resolveModule, host)));

        // A name that stands for several procedures is written, at each
        // reference, as the one its arguments suit, which their types
        // say; so this comes before whatever else asks for types.
        if (GenericLowering.TryLower(table, resolveModule) is { } specific)
        {
            table = new Builder(resolveInclude).Build(specific);
        }

        // A unit with a SELECT CASE is read again with its cases as the
        // conditions they stand for, and one with statements over arrays
        // as the loops they stand for, each with the variables made for
        // it declared.
        if (SelectCaseLowering.TryLower(table) is { } chosen)
        {
            table = new Builder(resolveInclude).Build(chosen);
        }

        return ArrayStatementLowering.TryLower(table) is { } lowered
            ? new Builder(resolveInclude).Build(lowered)
            : table;
    }

    private sealed class Draft(string name, SourceLocation firstSeenAt)
    {
        public string Name { get; } = name;

        public SourceLocation FirstSeenAt { get; } = firstSeenAt;

        public TypeSpecification? DeclaredType { get; set; }

        public IReadOnlyList<DimensionBound> Dimensions { get; set; } = [];

        public Expression? ConstantValue { get; set; }

        public ModuleOrigin? Origin { get; set; }

        public bool IsDummyArgument { get; set; }

        public bool IsEntryPoint { get; set; }

        public bool IsSaved { get; set; }

        public bool IsExternal { get; set; }

        public bool IsIntrinsic { get; set; }

        public bool IsStatementFunction { get; set; }

        public string? CommonBlock { get; set; }

        // Where the name is first used in each way, or null when it never is.
        public SourceLocation? CalledAt { get; set; }

        public SourceLocation? ReferencedAt { get; set; }

        public SourceLocation? UsedAsValueAt { get; set; }

        public SourceLocation? AssignedAt { get; set; }

        public Symbol ToSymbol(SymbolKind kind, TypeSpecification? type) => new(
            Name,
            kind,
            type,
            type is not null && DeclaredType is null,
            Dimensions,
            ConstantValue,
            IsDummyArgument,
            IsEntryPoint,
            IsSaved,
            IsExternal,
            IsIntrinsic,
            IsStatementFunction,
            FirstSeenAt.IncludeFile,
            FirstSeenAt.Line)
        {
            CommonBlock = CommonBlock,
            Origin = Origin,
        };
    }

    private sealed partial class Builder(Func<string, IncludeFile?> resolveInclude)
    {
        private readonly List<Draft> _entries = [];
        private readonly Dictionary<string, Draft> _byName = new(StringComparer.Ordinal);
        private readonly List<ParsedStatement> _entryPoints = [];
        private readonly List<DataGroup> _data = [];
        private readonly List<IReadOnlyList<Expression>> _equivalences = [];
        private readonly List<ParsedStatement> _statementFunctions = [];
        private readonly Stack<string> _includes = new();

        // The unit's common blocks in the order first named, each with its
        // variables in the order the statements put them there, and the
        // blocks a SAVE statement names with where it does.
        private readonly List<(string Name, List<string> Members)> _commons = [];
        private readonly Dictionary<string, SourceLocation> _savedBlocks = new(StringComparer.Ordinal);

        // The type an IMPLICIT statement gives each letter, A first; none
        // where the language's own rule stands.
        private readonly TypeSpecification?[] _implicit = new TypeSpecification?[26];

        private bool _isImplicitNone;
        private bool _hasImplicit;
        private bool _savesEverything;
        private bool _executableSeen;
        private bool _isFunction;

        // Whether the unit is a subroutine declared RECURSIVE, which may
        // call itself.
        private bool _isRecursive;

        public SymbolTable Build(ProgramUnit unit)
        {
            if (unit.Header is { } header)
            {
                var location = new SourceLocation(header.Source.Line, null);
                switch (header.Statement)
                {
                    case Statement.Subroutine subroutine:
                        _isRecursive = subroutine.IsRecursive;
                        AddEntryPoint(header, subroutine.Name, subroutine.Parameters, location);
                        break;
                    case Statement.Function function:
                        _isFunction = true;
                        AddEntryPoint(header, function.Name, function.Parameters, location);
                        if (function.ReturnType is not null)
                        {
                            SetType(Get(function.Name, location), function.ReturnType, location);
                        }

                        break;
                }
            }

            Visit(unit.Body, isNested: false);

            return new SymbolTable(
                unit,
                _isImplicitNone,
                _savesEverything,
                [.. _entries.Select(Finish)],
                _entryPoints,
                _data,
                _equivalences,
                _statementFunctions,
                FinishCommons());
        }

        private List<CommonBlock> FinishCommons()
        {
            foreach (var (block, location) in _savedBlocks)
            {
                if (!_commons.Exists(known => known.Name == block))
                {
                    throw location.Error($"SAVE names the common block {block}, and the program unit has no such block.");
                }
            }

            return [.. _commons.Select(block => new CommonBlock(block.Name, block.Members, _savedBlocks.ContainsKey(block.Name)))];
        }

        private void Visit(IReadOnlyList<Construct> body, bool isNested)
        {
            foreach (var construct in body)
            {
                switch (construct)
                {
                    case Construct.Simple simple:
                        Visit(simple.Statement, new SourceLocation(simple.Statement.Source.Line, null), isNested);
                        break;
                    case Construct.If block:
                        _executableSeen = true;
                        foreach (var branch in block.Branches)
                        {
                            Use(branch.Header.Statement, new SourceLocation(branch.Header.Source.Line, null));
                            Visit(branch.Body, isNested: true);
                        }

                        break;
                    case Construct.Loop loop:
                        _executableSeen = true;
                        Use(loop.Header.Statement, new SourceLocation(loop.Header.Source.Line, null));
                        Visit(loop.Body, isNested: true);
                        break;
                }
            }
        }

        private void Visit(ParsedStatement parsed, SourceLocation location, bool isNested)
        {
            var statement = parsed.Statement;

            // DATA may stand anywhere after the specification statements, and
            // ENTRY anywhere outside a block; neither is bound by the order
            // checked below.
            switch (statement)
            {
                case Statement.Data data:
                    _data.AddRange(data.Groups);
                    Use(data, location);
                    return;
                case Statement.Entry entry:
                    if (location.IncludeFile is not null)
                    {
                        throw location.Error("An ENTRY in an include file is not supported yet.");
                    }

                    AddEntryPoint(parsed, entry.Name, entry.Parameters, location);
                    return;
            }

            // Written like an assignment to an array element, but the name is no
            // array and nothing has executed yet: a statement function. The
            // standard wants every declaration before the first of these; the
            // reference sources declare the next one's type after it, and
            // compilers accept that, so it does not end the declarations.
            if (!isNested
                && !_executableSeen
                && statement is Statement.Assignment { Target: Expression.Reference target }
                && target.Arguments.All(argument => argument is Expression.Name)
                && !(_byName.TryGetValue(target.Identifier, out var known) && known.Dimensions.Count > 0))
            {
                AddStatementFunction(parsed, target, location);
                return;
            }

            if (!IsSpecification(statement))
            {
                if (location.IncludeFile is not null)
                {
                    throw location.Error("An include file that holds anything but declarations and DATA is not supported yet.");
                }

                _executableSeen = true;
                Use(statement, location);
                return;
            }

            if (isNested)
            {
                throw location.Error("A declaration cannot stand inside a block IF or a DO.");
            }

            if (_executableSeen)
            {
                throw location.Error("A declaration cannot follow the first executable statement of its program unit.");
            }

            switch (statement)
            {
                case Statement.TypeDeclaration declaration:
                    foreach (var entity in declaration.Entities)
                    {
                        var entry = Get(entity.Name, location);
                        SetType(entry, declaration.Type with { Length = entity.Length ?? declaration.Type.Length }, location);
                        SetDimensions(entry, entity.Dimensions, location);
                        Use(entry.DeclaredType?.Length?.Value, location);

                        // The attributes of Fortran 90 say of each name
                        // what a statement of FORTRAN 77 would.
                        entry.IsExternal |= declaration.IsExternal;
                        entry.IsSaved |= declaration.IsSaved;
                        if (declaration.IsExternal || declaration.IsSaved)
                        {
                            Check(entry, location);
                        }
                    }

                    foreach (var constant in declaration.Constants)
                    {
                        AddConstant(constant, location);
                    }

                    break;
                case Statement.Dimension dimension:
                    foreach (var entity in dimension.Entities)
                    {
                        SetDimensions(Get(entity.Name, location), entity.Dimensions, location);
                    }

                    break;
                case Statement.Parameter parameter:
                    foreach (var constant in parameter.Constants)
                    {
                        AddConstant(constant, location);
                    }

                    break;
                case Statement.ImplicitNone when _hasImplicit:
                case Statement.Implicit when _isImplicitNone:
                    throw location.Error("The program unit says IMPLICIT NONE and gives letters a type by IMPLICIT, and it is one or the other.");
                case Statement.ImplicitNone:
                    _isImplicitNone = true;
                    break;
                case Statement.Implicit given:
                    _hasImplicit = true;
                    foreach (var rule in given.Rules)
                    {
                        var letters = rule.First == rule.Last ? $"the letter {rule.First}" : $"the letters {rule.First}-{rule.Last}";
                        var type = WithSizeAsType(rule.Type, letters, location);
                        Use(type.Length?.Value, location);
                        for (var letter = rule.First; letter <= rule.Last; letter++)
                        {
                            if (_implicit[letter - 'A'] is not null)
                            {
                                throw location.Error($"The letter {letter} is given a type by IMPLICIT twice.");
                            }

                            _implicit[letter - 'A'] = type;
                        }
                    }

                    break;
                case Statement.Common common:
                    foreach (var block in common.Blocks)
                    {
                        var members = _commons.Find(known => known.Name == block.Name).Members;
                        if (members is null)
                        {
                            members = [];
                            _commons.Add((block.Name, members));
                        }

                        foreach (var entity in block.Entities)
                        {
                            var entry = Get(entity.Name, location);
                            if (entry.CommonBlock is not null)
                            {
                                throw location.Error($"{entry.Name} is put in a common block twice.");
                            }

                            entry.CommonBlock = block.Name;
                            members.Add(entry.Name);
                            SetDimensions(entry, entity.Dimensions, location);
                            Check(entry, location);
                        }
                    }

                    break;
                case Statement.Save save:
                    _savesEverything |= save.Names.Count == 0 && save.Blocks.Count == 0;
                    foreach (var block in save.Blocks)
                    {
                        _savedBlocks.TryAdd(block, location);
                    }

                    foreach (var name in save.Names)
                    {
                        var entry = Get(name, location);
                        entry.IsSaved = true;
                        Check(entry, location);
                    }

                    break;
                case Statement.External external:
                    foreach (var name in external.Names)
                    {
                        var entry = Get(name, location);
                        entry.IsExternal = true;
                        entry.Origin ??= external.Origins.GetValueOrDefault(name);
                        Check(entry, location);
                    }

                    break;
                case Statement.Generic generic:
                    {
                        // Until each reference is given the procedure it
                        // means, the name stands as a procedure of another
                        // unit, a function with the type of the first.
                        var entry = Get(generic.Name, location);
                        entry.IsExternal = true;
                        entry.DeclaredType ??= generic.Specifics.Count > 0 ? Get(generic.Specifics[0], location).DeclaredType : null;
                        Check(entry, location);
                    }

                    break;

                case Statement.Intrinsic intrinsic:
                    foreach (var name in intrinsic.Names)
                    {
                        var entry = Get(name, location);
                        entry.IsIntrinsic = true;
                        Check(entry, location);
                    }

                    break;
                case Statement.Equivalence equivalence:
                    _equivalences.AddRange(equivalence.Sets);
                    foreach (var item in equivalence.Sets.SelectMany(set => set))
                    {
                        Use(item, location);
                    }

                    break;
                case Statement.Include include:
                    VisitInclude(include.FileName, location);
                    break;
            }
        }

        private static bool IsSpecification(Statement statement) => statement is
            Statement.TypeDeclaration or Statement.Dimension or Statement.Parameter or Statement.ImplicitNone or Statement.Implicit
            or Statement.Common or Statement.Save or Statement.External or Statement.Intrinsic or Statement.Equivalence or Statement.Include
            or Statement.Interface or Statement.Generic;

        private void VisitInclude(string fileName, SourceLocation location)
        {
            if (_includes.Count == MaximumIncludeDepth)
            {
                throw location.Error($"Include files are nested more than {MaximumIncludeDepth} deep, which is taken to be a file that includes itself.");
            }

            var file = resolveInclude(fileName) ?? throw location.Error($"The include file '{fileName}' was not found.");

            _includes.Push(fileName);
            foreach (var construct in file.Body)
            {
                if (construct is not Construct.Simple simple)
                {
                    var line = construct is Construct.If block ? block.Branches[0].Header.Source.Line : ((Construct.Loop)construct).Header.Source.Line;
                    throw new SourceLocation(line, fileName).Error("An include file that holds anything but declarations and DATA is not supported yet.");
                }

                Visit(simple.Statement, new SourceLocation(simple.Statement.Source.Line, fileName), isNested: false);
            }

            _includes.Pop();
        }

        private void AddEntryPoint(ParsedStatement statement, string name, IReadOnlyList<string> parameters, SourceLocation location)
        {
            _entryPoints.Add(statement);

            var entry = Get(name, location);
            if (entry.IsEntryPoint)
            {
                throw location.Error($"{name} names two entries of the same program unit.");
            }

            entry.IsEntryPoint = true;
            Check(entry, location);

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var parameter in parameters)
            {
                if (!seen.Add(parameter))
                {
                    throw location.Error($"{parameter} appears twice in the argument list of {name}.");
                }

                var argument = Get(parameter, location);
                argument.IsDummyArgument = true;
                Check(argument, location);
            }
        }

        private void AddStatementFunction(ParsedStatement statement, Expression.Reference target, SourceLocation location)
        {
            var entry = Get(target.Identifier, location);
            if (entry.IsStatementFunction)
            {
                throw location.Error($"The statement function {entry.Name} is defined twice.");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var argument in target.Arguments)
            {
                var name = ((Expression.Name)argument).Identifier;
                if (!seen.Add(name))
                {
                    throw location.Error($"{name} appears twice in the argument list of the statement function {entry.Name}.");
                }

                // Its type is that of the unit's variable of the same name.
                Get(name, location).UsedAsValueAt ??= location;
            }

            entry.IsStatementFunction = true;
            Use(((Statement.Assignment)statement.Statement).Value, location);
            Check(entry, location);
            _statementFunctions.Add(statement);
        }

        private Draft Get(string name, SourceLocation location)
        {
            if (!_byName.TryGetValue(name, out var entry))
            {
                entry = new Draft(name, location);
                _byName.Add(name, entry);
                _entries.Add(entry);
            }

            return entry;
        }

        private static void SetType(Draft entry, TypeSpecification type, SourceLocation location)
        {
            if (entry.DeclaredType is not null)
            {
                throw location.Error($"{entry.Name} is given a type twice.");
            }

            entry.DeclaredType = WithSizeAsType(type, entry.Name, location);
        }

        // A number after a type that is not CHARACTER, REAL*8, is how many
        // bytes a value takes, which compilers of the time added to the
        // language and the libraries use. It names one of the types the
        // language has or it is refused: taken for nothing, REAL*8 would
        // be single precision.
        private static TypeSpecification WithSizeAsType(TypeSpecification type, string name, SourceLocation location)
        {
            if (type.Type == DataType.Character || type.Length is null)
            {
                return type;
            }

            var size = type.Length.Value is Expression.Literal { Type: DataType.Integer } literal
                ? int.Parse(literal.Text, CultureInfo.InvariantCulture)
                : throw location.Error($"{name} is given a length, and its type is not CHARACTER; only a number of bytes, as in REAL*8, may follow such a type.");

            DataType? sized = (type.Type, size) switch
            {
                (DataType.Integer, 4) => DataType.Integer,
                (DataType.Logical, 4) => DataType.Logical,
                (DataType.Real, 4) => DataType.Real,
                (DataType.Real, 8) => DataType.DoublePrecision,
                (DataType.Complex, 8) => DataType.Complex,
                (DataType.Complex, 16) => DataType.DoubleComplex,
                _ => null,
            };

            var keyword = type.Type switch
            {
                DataType.DoublePrecision => "DOUBLE PRECISION",
                DataType.DoubleComplex => "DOUBLE COMPLEX",
                _ => type.Type.ToString().ToUpperInvariant(),
            };
            return sized is { } known
                ? new TypeSpecification(known, null)
                : throw location.Error(
                    $"{name} is declared {keyword}*{size}, which is not supported: INTEGER*4, LOGICAL*4, REAL*4, REAL*8, COMPLEX*8 and COMPLEX*16 are.");
        }

        // A name made a constant, by PARAMETER or by the attribute of
        // that name.
        private void AddConstant(NamedConstant constant, SourceLocation location)
        {
            var entry = Get(constant.Name, location);
            if (entry.ConstantValue is not null)
            {
                throw location.Error($"{entry.Name} is given a value by PARAMETER twice.");
            }

            entry.ConstantValue = constant.Value;
            entry.Origin = constant.Origin;
            Use(constant.Value, location);
            Check(entry, location);
        }

        private void SetDimensions(Draft entry, IReadOnlyList<DimensionBound> dimensions, SourceLocation location)
        {
            if (dimensions.Count == 0)
            {
                return;
            }

            if (entry.Dimensions.Count > 0)
            {
                throw location.Error($"{entry.Name} is given dimensions twice.");
            }

            entry.Dimensions = dimensions;
            foreach (var bound in dimensions)
            {
                Use(bound.Lower, location);
                Use(bound.Upper, location);
            }

            Check(entry, location);
        }

        // Each of these pairs excludes the other; FORTRAN 77 allows none.
        private static void Check(Draft entry, SourceLocation location)
        {
            var isArray = entry.Dimensions.Count > 0;
            var isConstant = entry.ConstantValue is not null;

            string? conflict = null;
            if (entry.CommonBlock is not null
                && (isConstant || entry.IsDummyArgument || entry.IsSaved || entry.IsExternal || entry.IsIntrinsic || entry.IsEntryPoint || entry.IsStatementFunction))
            {
                // A variable of a block is kept with its block, by SAVE of
                // the block's name between slashes and not of its own.
                conflict = "in a common block and " + (entry.IsSaved ? "saved by its own name" : "anything but a variable");
            }
            else if (isConstant && entry.IsDummyArgument)
            {
                conflict = "a named constant and a dummy argument";
            }
            else if (isConstant && isArray)
            {
                conflict = "a named constant and an array";
            }
            else if (isConstant && entry.IsSaved)
            {
                conflict = "a named constant and saved";
            }
            else if (isConstant && (entry.IsExternal || entry.IsIntrinsic || entry.IsEntryPoint))
            {
                conflict = "a named constant and a procedure";
            }
            else if (entry.IsExternal && entry.IsIntrinsic)
            {
                conflict = "external and intrinsic";
            }
            else if (isArray && (entry.IsExternal || entry.IsIntrinsic || entry.IsEntryPoint))
            {
                conflict = "an array and a procedure";
            }
            else if (entry.IsSaved && entry.IsDummyArgument)
            {
                conflict = "saved and a dummy argument";
            }
            else if (entry.IsSaved && (entry.IsExternal || entry.IsIntrinsic || entry.IsEntryPoint))
            {
                conflict = "saved and a procedure";
            }
            else if (entry.IsEntryPoint && (entry.IsDummyArgument || entry.IsExternal || entry.IsIntrinsic))
            {
                conflict = "an entry of this program unit and something else";
            }
            else if (entry.IsIntrinsic && entry.IsDummyArgument)
            {
                conflict = "intrinsic and a dummy argument";
            }
            else if (entry.IsStatementFunction
                && (isArray || isConstant || entry.IsSaved || entry.IsDummyArgument || entry.IsEntryPoint || entry.IsExternal || entry.IsIntrinsic))
            {
                conflict = "a statement function and something else";
            }

            if (conflict is not null)
            {
                throw location.Error($"{entry.Name} cannot be both {conflict}.");
            }
        }
    }
}
