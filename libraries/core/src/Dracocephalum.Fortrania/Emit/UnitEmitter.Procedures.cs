using System.Globalization;
using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Emit;

/// <content>
/// Writes procedures passed as arguments. One is passed as two values, as
/// a text is its address and its length: the address of a static method,
/// since C# gives no address of an instance method, and the object the
/// method is to be given first, which is the library the procedure is of.
/// The method is a forwarder that calls the procedure on that library,
/// written in the file of the unit that passes it. A dummy procedure is a
/// pointer to such a method with its object after it. The pointer's type
/// says what it takes where the unit's own calls show that, and nothing
/// where the unit only passes it on, as the language itself asks nothing
/// there.
/// </content>
internal sealed partial class UnitEmitter
{
    private const string Untyped = "void*";

    // The functions of the language a program may pass as arguments, by
    // their specific names, each with the type of its arguments; the
    // runtime has a method for each. LEN and INDEX, whose arguments bring
    // lengths that a convention places, are not among them yet.
    private static readonly Dictionary<string, DataType> PassedIntrinsics = new(StringComparer.Ordinal)
    {
        ["AINT"] = DataType.Real, ["DINT"] = DataType.DoublePrecision, ["ANINT"] = DataType.Real, ["DNINT"] = DataType.DoublePrecision,
        ["NINT"] = DataType.Real, ["IDNINT"] = DataType.DoublePrecision,
        ["IABS"] = DataType.Integer, ["ABS"] = DataType.Real, ["DABS"] = DataType.DoublePrecision, ["CABS"] = DataType.Complex,
        ["MOD"] = DataType.Integer, ["AMOD"] = DataType.Real, ["DMOD"] = DataType.DoublePrecision,
        ["ISIGN"] = DataType.Integer, ["SIGN"] = DataType.Real, ["DSIGN"] = DataType.DoublePrecision,
        ["IDIM"] = DataType.Integer, ["DIM"] = DataType.Real, ["DDIM"] = DataType.DoublePrecision, ["DPROD"] = DataType.Real,
        ["AIMAG"] = DataType.Complex, ["CONJG"] = DataType.Complex,
        ["SQRT"] = DataType.Real, ["DSQRT"] = DataType.DoublePrecision, ["CSQRT"] = DataType.Complex,
        ["EXP"] = DataType.Real, ["DEXP"] = DataType.DoublePrecision, ["CEXP"] = DataType.Complex,
        ["ALOG"] = DataType.Real, ["DLOG"] = DataType.DoublePrecision, ["CLOG"] = DataType.Complex,
        ["ALOG10"] = DataType.Real, ["DLOG10"] = DataType.DoublePrecision,
        ["SIN"] = DataType.Real, ["DSIN"] = DataType.DoublePrecision, ["CSIN"] = DataType.Complex,
        ["COS"] = DataType.Real, ["DCOS"] = DataType.DoublePrecision, ["CCOS"] = DataType.Complex,
        ["TAN"] = DataType.Real, ["DTAN"] = DataType.DoublePrecision,
        ["ASIN"] = DataType.Real, ["DASIN"] = DataType.DoublePrecision, ["ACOS"] = DataType.Real, ["DACOS"] = DataType.DoublePrecision,
        ["ATAN"] = DataType.Real, ["DATAN"] = DataType.DoublePrecision, ["ATAN2"] = DataType.Real, ["DATAN2"] = DataType.DoublePrecision,
        ["SINH"] = DataType.Real, ["DSINH"] = DataType.DoublePrecision, ["COSH"] = DataType.Real, ["DCOSH"] = DataType.DoublePrecision,
        ["TANH"] = DataType.Real, ["DTANH"] = DataType.DoublePrecision,
    };

    // What the unit's own calls show of each of its dummy procedures.
    private readonly Dictionary<string, ProcedureShape?> _ownShapes = new(StringComparer.Ordinal);

    // The forwarders the unit needs, by the procedure each forwards to,
    // with the type of a pointer to each.
    private readonly Dictionary<string, (string Name, string Type)> _forwarders = new(StringComparer.Ordinal);
    private readonly List<TreeMethod> _forwarderMethods = [];

    private ExpressionTyper? _typer;

    private static bool IsProcedure(Symbol symbol) =>
        symbol.Kind is SymbolKind.ExternalFunction or SymbolKind.Subroutine or SymbolKind.ExternalProcedure or SymbolKind.IntrinsicFunction;

    private void CollectDummyProcedures()
    {
        if (!_table.Symbols.Any(symbol => symbol.IsDummyArgument && IsProcedure(symbol)))
        {
            return;
        }

        foreach (var argument in UnitSummarizer.Summarize(_table).EntryPoints.SelectMany(entry => entry.Arguments))
        {
            _ownShapes[argument.Name] = argument.Shape;
        }
    }

    // The type of a dummy procedure of this unit, as its methods take it.
    private string OwnProcedureType(Symbol dummy) => ProcedureType(_ownShapes.GetValueOrDefault(dummy.Name));

    private string ProcedureType(ProcedureShape? shape) => shape is null
        ? Untyped
        : PointerType(shape.ResultType, shape.Arguments.Select(type => type is { } data ? (AddressType(data), false) : (Untyped, true)));

    private static string AddressType(DataType type) => type.ToCSharpStorageType() + "*";

    private const string TargetType = "object";

    // The name of what a dummy procedure belongs to, which follows it.
    private static string TargetName(string procedure) => procedure + "_target";

    // The type of a pointer to a method that takes what it belongs to and
    // then what a procedure takes, each a type as a parameter has it. A
    // character argument, which is the one of type byte*, brings its
    // length, placed as the convention has it, and a procedure what it
    // belongs to, straight after it.
    private string PointerType(DataType? result, IEnumerable<(string Type, bool IsProcedure)> arguments)
    {
        var addresses = new List<string> { TargetType };
        var lengths = new List<string>();

        if (result == DataType.Character)
        {
            addresses.Add("byte*");
            addresses.Add("int");
        }

        foreach (var (argument, isProcedure) in arguments)
        {
            addresses.Add(argument);
            if (isProcedure)
            {
                addresses.Add(TargetType);
            }
            else if (argument == "byte*")
            {
                (_options.Convention.TextLengthsComeLast ? lengths : addresses).Add("int");
            }
        }

        var returns = result is { } type ? ResultType(type) : "void";
        return $"delegate*<{string.Join(", ", addresses.Concat(lengths))}, {returns}>";
    }

    // A procedure named as an actual argument, and what it belongs to: a
    // dummy procedure of this unit as it came, any other as the address of
    // a forwarder to it with the library that has it. The pointer is cast
    // where the procedure called takes it as another type than it has
    // here, which costs nothing when the program runs.
    private (TreeExpression Pointer, TreeExpression Target) PassedProcedure(Symbol procedure, DummyArgument? dummy)
    {
        if (_ownArguments is not null)
        {
            throw Unsupported("a statement function that passes a procedure on");
        }

        var wanted = dummy is null ? Untyped : ProcedureType(dummy.Shape);

        if (procedure.IsDummyArgument)
        {
            var name = new TreeExpression.Local(Local(procedure));
            return (
                OwnProcedureType(procedure) == wanted ? name : new TreeExpression.Converted(wanted, name),
                new TreeExpression.Local(TargetName(Local(procedure))));
        }

        // A function of the language is passed under its specific name
        // (15.10), and is then a method of the runtime in the form a
        // passed procedure has. It belongs to nothing, and is given this
        // library where a procedure is given its own.
        if (procedure.Kind == SymbolKind.IntrinsicFunction)
        {
            if (!PassedIntrinsics.TryGetValue(procedure.Name, out var argument))
            {
                throw Unsupported($"{procedure.Name} as an argument: a function of the language is passed under a specific name, and not one that converts a type, compares character values, or takes any number of arguments");
            }

            var intrinsic = Intrinsics.Find(procedure.Name)!;
            var type = PointerType(intrinsic.Result ?? argument, Enumerable.Repeat((AddressType(argument), false), intrinsic.MinimumArguments));
            var method = new TreeExpression.AddressOf(new TreeExpression.Local($"global::Dracocephalum.Fortrania.Runtime.FortranSpecificFunctions.{procedure.Name}"));
            return (
                type == wanted ? method : new TreeExpression.Converted(wanted, new TreeExpression.Converted(type, method)),
                new TreeExpression.Local("this"));
        }

        var target = FindAnywhere(procedure.Name)
            ?? throw Unsupported("a procedure as an argument that the program does not define");

        var forwarder = Forwarder(target);
        var address = new TreeExpression.AddressOf(new TreeExpression.Local(forwarder.Name));
        return (
            forwarder.Type == wanted
                ? address
                : new TreeExpression.Converted(wanted, new TreeExpression.Converted(forwarder.Type, address)),
            new TreeExpression.Local(FindOwner(target.Name)?.Accessor ?? "this"));
    }

    private (string Name, string Type) Forwarder(ProcedureInterface target)
    {
        if (_forwarders.TryGetValue(target.Name, out var known))
        {
            return known;
        }

        var parameters = new List<string> { $"{TargetType} target" };
        var parameterLengths = new List<string>();
        var passed = new List<string>();
        var passedLengths = new List<string>();
        var types = new List<(string Type, bool IsProcedure)>();
        var lengthsComeLast = _options.Convention.TextLengthsComeLast;

        if (target.ResultType == DataType.Character)
        {
            parameters.Add("byte* result");
            parameters.Add("int result_len");
            passed.Add("result");
            passed.Add("result_len");
        }

        for (var index = 0; index < target.Arguments.Count; index++)
        {
            var argument = target.Arguments[index];
            var name = string.Create(CultureInfo.InvariantCulture, $"a{index + 1}");
            var isProcedure = argument.Kind is not (DummyArgumentKind.Variable or DummyArgumentKind.Array);
            var type = isProcedure ? ProcedureType(argument.Shape) : AddressType(argument.Type!.Value);

            types.Add((type, isProcedure));
            parameters.Add($"{type} {name}");
            passed.Add(name);
            if (isProcedure)
            {
                parameters.Add($"{TargetType} {TargetName(name)}");
                passed.Add(TargetName(name));
            }
            else if (type == "byte*")
            {
                (lengthsComeLast ? parameterLengths : parameters).Add($"int {name}_len");
                (lengthsComeLast ? passedLengths : passed).Add($"{name}_len");
            }
        }

        // What is passed is called through a pointer typed by its
        // arguments and its result, which has no place for the number a
        // subroutine with alternate returns gives back.
        if (target.AlternateReturns > 0)
        {
            throw Unsupported("a subroutine with alternate returns as an argument");
        }

        var forwarder = (Name: $"_{MemberStem}_passes_{target.Name}", Type: PointerType(target.ResultType, types));
        var returns = target.ResultType is { } result ? ResultType(result) : "void";
        var owner = FindOwner(target.Name)?.QualifiedName ?? _options.ClassName;
        var library = new TreeExpression.Local("library");
        var forwarded = new TreeExpression.MemberCall(
            library,
            _options.Convention.ProcedureName(target.Name),
            [.. passed.Concat(passedLengths).Select(name => new TreeExpression.Local(name))]);
        _forwarderMethods.Add(new TreeMethod(
            [],
            returns,
            forwarder.Name,
            [.. parameters.Concat(parameterLengths)],
            [],
            [],
            [
                // A procedure reached through an argument runs in a copy of
                // the arena of its own, since it may call back into a library
                // whose chain of calls is still running; the copy is closed
                // however the call ends.
                // What it is given is the library that has the procedure,
                // which whoever passed it saw to: nothing is checked.
                new TreeStatement.Declare(owner, "library", new TreeExpression.Call($"Unsafe.As<{owner}>", [new TreeExpression.Local("target")])),
                new TreeStatement.Evaluate(new TreeExpression.Call("library.Context.StaticLayoutArena.Push", [])),
                new TreeStatement.TryFinally(
                    [target.ResultType is null ? new TreeStatement.Evaluate(forwarded) : new TreeStatement.Return(forwarded)],
                    [new TreeStatement.Evaluate(new TreeExpression.Call("library.Context.StaticLayoutArena.Pop", []))]),
            ])
        {
            IsPublic = false,
            IsStatic = true,
        });

        _forwarders[target.Name] = forwarder;
        return forwarder;
    }

    // A call of a dummy procedure: through the pointer, with what came
    // with it first. The pointer is taken as what this call needs it to be, and
    // cast where the method's parameter does not say so already.
    private TreeExpression.Invoke CallThrough(Symbol dummy, IReadOnlyList<Expression> arguments, IEnumerable<TreeExpression> passed)
    {
        if (_ownArguments is not null)
        {
            throw Unsupported("a statement function that calls a procedure passed as an argument");
        }

        _typer ??= new ExpressionTyper(_table);
        var at = new SourceLocation(_line, null);
        var shape = new ProcedureShape(
            dummy.Kind == SymbolKind.ExternalFunction ? dummy.Type!.Type : null,
            [.. arguments.Select(argument => _typer.ResolveArgumentType(argument, at))]);

        var needed = ProcedureType(shape);
        TreeExpression name = new TreeExpression.Local(Local(dummy));
        var pointer = OwnProcedureType(dummy) == needed ? name : new TreeExpression.Converted(needed, name);
        return new TreeExpression.Invoke(pointer, [new TreeExpression.Local(TargetName(Local(dummy))), .. passed]);
    }
}
