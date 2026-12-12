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
    public static ProgramUnit Lower(ProgramUnit unit, Func<string, ModuleExports?> resolveModule)
    {
        if (!unit.Body.Any(construct => construct is Construct.Simple { Statement.Statement: Statement.Use }))
        {
            return unit;
        }

        var body = new List<Construct>();
        foreach (var construct in unit.Body)
        {
            if (construct is not Construct.Simple { Statement: { Statement: Statement.Use use } parsed })
            {
                body.Add(construct);
                continue;
            }

            // The first declaration has the comments of the USE.
            var source = parsed.Source;
            foreach (var declaration in Declare(use, resolveModule, new SourceLocation(source.Line, null)))
            {
                body.Add(new Construct.Simple(new ParsedStatement(declaration, source)));
                source = source with { Label = null, LeadingComments = [], InteriorComments = [] };
            }
        }

        return unit with { Body = body };
    }

    private static IEnumerable<Statement> Declare(Statement.Use use, Func<string, ModuleExports?> resolveModule, SourceLocation at)
    {
        // A module of the program's stands before one of the language's
        // own of the same name, unless the statement says INTRINSIC.
        var module = (use.IsIntrinsic ? null : resolveModule(use.ModuleName)) ?? ModuleExports.FindIntrinsic(use.ModuleName)
            ?? throw at.Error(use.IsIntrinsic
                ? $"{use.ModuleName} is used as a module of the language's own, and none of that name is known here."
                : $"The module {use.ModuleName} is used, and no source of the translation has it.");

        foreach (var name in use.Names)
        {
            if (!module.Constants.Any(constant => constant.Name == name.Remote))
            {
                throw at.Error($"{name.Remote} is asked of the module {module.Name}, which has no such constant.");
            }
        }

        // With ONLY the names listed, in the order listed; without it
        // every name, those listed under the names they are given.
        var brought = use.HasOnly
            ? use.Names.Select(name => (name.Local, Constant: module.Constants.First(constant => constant.Name == name.Remote)))
            : module.Constants.Select(constant => (use.Names.FirstOrDefault(name => name.Remote == constant.Name)?.Local ?? constant.Name, Constant: constant));
        foreach (var (local, constant) in brought)
        {
            var length = constant.Length is { } characters
                ? new LengthSpecification(new Expression.Literal(DataType.Integer, characters.ToString(CultureInfo.InvariantCulture)))
                : null;
            yield return new Statement.TypeDeclaration(new TypeSpecification(constant.Type, length), [new DeclaredEntity(local, [], null)])
            {
                Constants = [new NamedConstant(local, ToExpression(constant.Value)) { Origin = new ModuleOrigin(module.Name, constant.Name, module.Owner) }],
            };
        }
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
