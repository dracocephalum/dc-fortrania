using System.Globalization;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Writes each <c>USE</c> of a program unit as the declarations of what it
/// brings in: for a module of constants, a named constant of the unit for
/// each, under the name the <c>USE</c> gives it, with its value and with
/// where it came from. It is done on the unit as it was parsed, before
/// kinds are written as types, since a kind is often a constant of a
/// module.
/// </summary>
/// <remarks>
/// <c>PENDING.md</c>, <em>Free form and modules: the design to build
/// from</em>, has what this is the first part of.
/// </remarks>
internal static class UseLowering
{
    /// <summary>Gives a unit with each <c>USE</c> written as declarations, or the unit itself where it has none.</summary>
    /// <param name="unit">The unit as it was parsed.</param>
    /// <param name="resolveModule">What gives a module by its name, in upper case, or nothing where no source has one.</param>
    /// <exception cref="FortranAnalysisException">A module is not known, or does not have a name the unit asks of it.</exception>
    public static ProgramUnit Lower(ProgramUnit unit, Func<string, ModuleExports?> resolveModule) => Lower(unit, resolveModule, null);

    /// <summary>
    /// Gives a unit with each <c>USE</c> written as declarations, and, for
    /// a procedure of a module, with what its module has declared for it
    /// as well: a procedure sees the names of the module it stands in,
    /// but for those it declares itself or brings in under the same name.
    /// </summary>
    /// <param name="unit">The unit as it was parsed.</param>
    /// <param name="resolveModule">What gives a module by its name, in upper case, or nothing where no source has one.</param>
    /// <param name="host">The module the unit is a procedure of, in upper case; nothing for a unit that stands in none.</param>
    /// <exception cref="FortranAnalysisException">A module is not known, or does not have a name the unit asks of it.</exception>
    public static ProgramUnit Lower(ProgramUnit unit, Func<string, ModuleExports?> resolveModule, string? host)
    {
        if (host is null && !unit.Body.Any(construct => construct is Construct.Simple { Statement.Statement: Statement.Use }))
        {
            return unit;
        }

        // A name may come in more than once, by the unit's own USE and by
        // one of the unit it stands in, or through two modules that show
        // the same: it is declared the first time.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var body = new List<Construct>();
        if (host is not null)
        {
            // What the module has, declared first, as a USE of the module
            // with nothing listed would declare it.
            var source = (unit.Header ?? unit.End).Source with { Label = null, LeadingComments = [], InteriorComments = [] };
            var own = GetOwnNames(unit);
            var at = new SourceLocation(source.Line, null);
            body.AddRange(Declare(new Statement.Use(host, false, false, []), resolveModule, at, own, seen)
                .Select(Construct (declaration) => new Construct.Simple(new ParsedStatement(declaration, source))));
        }

        foreach (var construct in unit.Body)
        {
            if (construct is not Construct.Simple { Statement: { Statement: Statement.Use use } parsed })
            {
                body.Add(construct);
                continue;
            }

            // The first declaration has the comments of the USE.
            var source = parsed.Source;
            foreach (var declaration in Declare(use, resolveModule, new SourceLocation(source.Line, null), [], seen))
            {
                body.Add(new Construct.Simple(new ParsedStatement(declaration, source)));
                source = source with { Label = null, LeadingComments = [], InteriorComments = [] };
            }
        }

        return unit with { Body = body };
    }

    // The names a unit gives a meaning itself: its own, its arguments,
    // what it declares, and what its USE statements bring in under a
    // name. A name of the module it stands in gives way to each.
    internal static HashSet<string> GetOwnNames(ProgramUnit unit)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        switch (unit.Header?.Statement)
        {
            case Statement.Subroutine subroutine:
                names.Add(subroutine.Name);
                names.UnionWith(subroutine.Parameters);
                break;
            case Statement.Function function:
                names.Add(function.Name);
                names.UnionWith(function.Parameters);
                break;
        }

        foreach (var construct in unit.Body)
        {
            switch (construct)
            {
                case Construct.Simple { Statement.Statement: Statement.TypeDeclaration declaration }:
                    names.UnionWith(declaration.Entities.Select(entity => entity.Name));
                    break;
                case Construct.Simple { Statement.Statement: Statement.Dimension dimension }:
                    names.UnionWith(dimension.Entities.Select(entity => entity.Name));
                    break;
                case Construct.Simple { Statement.Statement: Statement.Parameter parameter }:
                    names.UnionWith(parameter.Constants.Select(constant => constant.Name));
                    break;
                case Construct.Simple { Statement.Statement: Statement.External external }:
                    names.UnionWith(external.Names);
                    break;
                case Construct.Simple { Statement.Statement: Statement.Use use }:
                    names.UnionWith(use.Names.Select(name => name.Local));
                    break;
            }
        }

        return names;
    }

    private static IEnumerable<Statement> Declare(
        Statement.Use use,
        Func<string, ModuleExports?> resolveModule,
        SourceLocation at,
        HashSet<string> except,
        HashSet<string> seen)
    {
        // A module of the program's stands before one of the language's
        // own of the same name, unless the statement says INTRINSIC.
        var module = (use.IsIntrinsic ? null : resolveModule(use.ModuleName)) ?? ModuleExports.FindIntrinsic(use.ModuleName)
            ?? throw at.Error(use.IsIntrinsic
                ? $"{use.ModuleName} is used as a module of the language's own, and none of that name is known here."
                : $"The module {use.ModuleName} is used, and no source of the translation has it.");

        foreach (var name in use.Names)
        {
            if (!module.Constants.Any(constant => constant.Name == name.Remote)
                && !module.Procedures.Any(procedure => procedure.Name == name.Remote)
                && !module.Generics.Any(generic => generic.Name == name.Remote))
            {
                throw at.Error($"{name.Remote} is asked of the module {module.Name}, which has no such constant and no such procedure.");
            }
        }

        // With ONLY the names listed, in the order listed; without it
        // every name, those listed under the names they are given.
        var brought = use.HasOnly
            ? use.Names.Select(name => (Local: name.Local, Constant: module.Constants.FirstOrDefault(constant => constant.Name == name.Remote)))
            : module.Constants.Select(constant => (Local: use.Names.FirstOrDefault(name => name.Remote == constant.Name)?.Local ?? constant.Name, Constant: (ModuleConstant?)constant));
        foreach (var (local, constant) in brought.Where(pair => pair.Constant is not null && !except.Contains(pair.Local) && seen.Add(pair.Local)))
        {
            var length = constant!.Length is { } characters
                ? new LengthSpecification(new Expression.Literal(DataType.Integer, characters.ToString(CultureInfo.InvariantCulture)))
                : null;
            yield return new Statement.TypeDeclaration(new TypeSpecification(constant.Type, length), [new DeclaredEntity(local, [], null)])
            {
                Constants = [new NamedConstant(local, ToExpression(constant.Value)) { Origin = new ModuleOrigin(module.Name, constant.Name, module.Owner) }],
            };
        }

        // A procedure of the module is declared as a procedure of another
        // unit is, with where it comes from, and a function with the type
        // it gives: a unit that uses a module is told all of that.
        var procedures = use.HasOnly
            ? use.Names.Select(name => (Local: name.Local, Procedure: module.Procedures.FirstOrDefault(procedure => procedure.Name == name.Remote)))
            : module.Procedures.Select(procedure => (Local: use.Names.FirstOrDefault(name => name.Remote == procedure.Name)?.Local ?? procedure.Name, Procedure: (ModuleProcedure?)procedure));
        foreach (var (local, procedure) in procedures.Where(pair => pair.Procedure is not null && !except.Contains(pair.Local) && seen.Add(pair.Local)))
        {
            foreach (var declaration in DeclareProcedure(local, procedure!, at))
            {
                yield return declaration;
            }
        }

        // A name that stands for several procedures brings each of them
        // in under a name no program can write, and is itself written as
        // the statement that lists those: which of them a reference means
        // is found when the types of its arguments are known.
        var generics = use.HasOnly
            ? use.Names.Select(name => (Local: name.Local, Generic: module.Generics.FirstOrDefault(generic => generic.Name == name.Remote)))
            : module.Generics.Select(generic => (Local: use.Names.FirstOrDefault(name => name.Remote == generic.Name)?.Local ?? generic.Name, Generic: (ModuleGeneric?)generic));
        foreach (var (local, generic) in generics.Where(pair => pair.Generic is not null && !except.Contains(pair.Local) && seen.Add(pair.Local)))
        {
            var hidden = new List<string>();
            foreach (var specific in generic!.Specifics)
            {
                hidden.Add($"{local}${specific.Origin.Module}${specific.Origin.Name}");
                foreach (var declaration in DeclareProcedure(hidden[^1], specific, at))
                {
                    yield return declaration;
                }
            }

            yield return new Statement.Generic(local, hidden);
        }
    }

    private static IEnumerable<Statement> DeclareProcedure(string local, ModuleProcedure procedure, SourceLocation at)
    {
        if (procedure.Interface.ResultType is DataType.Character)
        {
            throw at.Error($"{procedure.Origin.Name} of the module {procedure.Origin.Module} gives text, which is not handled yet for a function of a module.");
        }

        if (procedure.Interface.ResultType is { } result)
        {
            yield return new Statement.TypeDeclaration(new TypeSpecification(result, null), [new DeclaredEntity(local, [], null)]);
        }

        yield return new Statement.External([local])
        {
            Origins = new Dictionary<string, ModuleOrigin>(StringComparer.Ordinal) { [local] = procedure.Origin },
        };
    }

    // A value as the language writes it, so that it is read back as the
    // same value: a number by the fewest digits that give it again.
    private static Expression ToExpression(Constant value)
    {
        static Expression Sign(bool isNegative, Expression magnitude) =>
            isNegative ? new Expression.Unary(UnaryOperator.Minus, magnitude) : magnitude;
        static Expression Real(float number) => Sign(
            float.IsNegative(number),
            new Expression.Literal(DataType.Real, WithExponent(MathF.Abs(number).ToString("R", CultureInfo.InvariantCulture), 'E')));
        static Expression Double(double number) => Sign(
            double.IsNegative(number),
            new Expression.Literal(DataType.DoublePrecision, WithExponent(Math.Abs(number).ToString("R", CultureInfo.InvariantCulture), 'D')));

        return value switch
        {
            Constant.Integer integer => Sign(integer.Value < 0, new Expression.Literal(DataType.Integer, Math.Abs((long)integer.Value).ToString(CultureInfo.InvariantCulture))),
            Constant.Real real => Real(real.Value),
            Constant.DoublePrecision wide => Double(wide.Value),
            Constant.Complex complex => new Expression.ComplexLiteral(Real(complex.RealPart), Real(complex.ImaginaryPart)),
            Constant.DoubleComplex complex => new Expression.ComplexLiteral(Double(complex.RealPart), Double(complex.ImaginaryPart)),
            Constant.Logical logical => new Expression.Literal(DataType.Logical, logical.Value ? ".TRUE." : ".FALSE."),
            Constant.Character text => new Expression.Literal(DataType.Character, "'" + text.Value.Replace("'", "''", StringComparison.Ordinal) + "'"),
            _ => throw new ArgumentOutOfRangeException(nameof(value)),
        };
    }

    // A number with the exponent letter of its precision, which is what
    // says how wide it is: "0.5" as 0.5E0 or 0.5D0, "1E-07" as 1.0E-07.
    private static string WithExponent(string digits, char letter)
    {
        var exponent = digits.IndexOf('E', StringComparison.Ordinal);
        var mantissa = exponent < 0 ? digits : digits[..exponent];
        if (!mantissa.Contains('.', StringComparison.Ordinal))
        {
            mantissa += ".0";
        }

        return mantissa + letter + (exponent < 0 ? "0" : digits[(exponent + 1)..]);
    }
}
