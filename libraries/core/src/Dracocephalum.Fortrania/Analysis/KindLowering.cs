using System.Globalization;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Writes the kinds of Fortran 90 in a program unit as the types of
/// FORTRAN 77 they name: <c>REAL(WP)</c> as <c>DOUBLE PRECISION</c> where
/// <c>WP</c> is eight, <c>0.5_WP</c> as <c>0.5D0</c>, <c>REAL ( X, WP )</c>
/// as <c>DBLE ( X )</c>, and <c>KIND ( 1.D0 )</c> as the number it is. It
/// is done on the unit as it was parsed, before its names are gathered,
/// so that nothing after it knows of kinds.
/// </summary>
/// <remarks>
/// <para>
/// A kind is a whole number known when translating: a number, a named
/// constant of the unit given one, or what <c>KIND</c>,
/// <c>SELECTED_REAL_KIND</c> or <c>SELECTED_INT_KIND</c> gives. The kinds
/// are the reference compiler's, the bytes of one number: four and eight
/// for a real and for each part of a complex value, four for a whole
/// number and a logical. A kind there is no type for is refused.
/// </para>
/// <para>
/// <c>PENDING.md</c>, <em>Free form and modules: the design to build
/// from</em>, has what this is a part of.
/// </para>
/// </remarks>
internal sealed class KindLowering
{
    // The named constants of the unit so far that are whole numbers
    // known here, which is what a kind may be given by, and the types of
    // the names declared so far, for KIND of a name.
    private readonly Dictionary<string, long> _numbers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DataType> _types = new(StringComparer.Ordinal);
    private bool _hasLowered;

    private KindLowering()
    {
    }

    /// <summary>Gives a unit with its kinds written as the types they name, or the unit itself where it has none.</summary>
    /// <param name="unit">The unit as it was parsed.</param>
    /// <exception cref="FortranAnalysisException">A kind is not known when translating, or there is no type for it.</exception>
    public static ProgramUnit Lower(ProgramUnit unit)
    {
        var lowering = new KindLowering();
        var header = unit.Header is null ? null : lowering.Lower(unit.Header);
        var body = lowering.Lower(unit.Body);
        return lowering._hasLowered ? unit with { Header = header, Body = body } : unit;
    }

    private static DataType GetType(DataType written, long kind, SourceLocation at) => (written, kind) switch
    {
        (DataType.Real, 4) => DataType.Real,
        (DataType.Real, 8) => DataType.DoublePrecision,
        (DataType.Complex, 4) => DataType.Complex,
        (DataType.Complex, 8) => DataType.DoubleComplex,
        (DataType.Integer, 4) => DataType.Integer,
        (DataType.Logical, 4) => DataType.Logical,
        _ => throw at.Error(
            $"{written.ToString().ToUpperInvariant()} of kind {kind} is not supported: REAL and COMPLEX of kinds 4 and 8 are, and INTEGER and LOGICAL of kind 4."),
    };

    private List<Construct> Lower(IReadOnlyList<Construct> body) =>
    [
        .. body.Select(Construct (construct) => construct switch
        {
            Construct.Simple simple => simple with { Statement = Lower(simple.Statement) },
            Construct.If block => block with
            {
                Branches = [.. block.Branches.Select(branch => new IfBranch(Lower(branch.Header), Lower(branch.Body)))],
                End = Lower(block.End),
            },
            Construct.Loop loop => LowerLoop(loop),
            _ => construct,
        }),
    ];

    // A loop that ends at a labelled statement has that statement as its
    // last and as its end, and the two are to stay one.
    private Construct.Loop LowerLoop(Construct.Loop loop)
    {
        var body = Lower(loop.Body);
        return loop with
        {
            Header = Lower(loop.Header),
            Body = body,
            End = loop.EndsAtLabel && body is [.., Construct.Simple last] ? last.Statement : loop.End,
        };
    }

    private ParsedStatement Lower(ParsedStatement parsed)
    {
        var at = new SourceLocation(parsed.Source.Line, null);
        var statement = parsed.Statement;
        var before = _hasLowered;
        _hasLowered = false;

        // The type of a declaration and of a function first, then every
        // expression; and what the statement declares is noted for the
        // statements after it.
        var lowered = statement switch
        {
            Statement.TypeDeclaration declaration => declaration with { Type = Lower(declaration.Type, at) },
            Statement.Function { ReturnType: { } type } function => function with { ReturnType = Lower(type, at) },
            _ => statement,
        };
        lowered = SyntaxRewriter.Rewrite(lowered, expression => SyntaxRewriter.Rewrite(expression, part => TryLower(part, at)));
        Note(lowered, at);

        var changed = _hasLowered;
        _hasLowered |= before;
        return changed ? parsed with { Statement = lowered } : parsed;
    }

    private TypeSpecification Lower(TypeSpecification type, SourceLocation at)
    {
        if (type.Kind is null)
        {
            return type;
        }

        _hasLowered = true;
        if (type.Type is DataType.DoublePrecision or DataType.DoubleComplex || type.Length is not null)
        {
            throw at.Error("A kind is given to a type that has its size already.");
        }

        return new TypeSpecification(GetType(type.Type, Evaluate(type.Kind, at), at), null);
    }

    private void Note(Statement statement, SourceLocation at)
    {
        switch (statement)
        {
            case Statement.TypeDeclaration declaration:
                foreach (var entity in declaration.Entities)
                {
                    _types[entity.Name] = declaration.Type.Type;
                }

                Note(declaration.Constants, at);
                break;
            case Statement.Parameter parameter:
                Note(parameter.Constants, at);
                break;
        }
    }

    // A named constant is noted where its value is a whole number this
    // can work out; any other is none of its business.
    private void Note(IReadOnlyList<NamedConstant> constants, SourceLocation at)
    {
        foreach (var constant in constants)
        {
            if (_types.GetValueOrDefault(constant.Name, DataType.Integer) == DataType.Integer && TryEvaluate(constant.Value, at) is { } value)
            {
                _numbers[constant.Name] = value;
            }
        }
    }

    // What stands for a part of an expression that has a kind in it, or
    // nothing for a part that has none.
    private Expression? TryLower(Expression part, SourceLocation at)
    {
        switch (part)
        {
            case Expression.Literal { Kind: { } kind } literal:
                _hasLowered = true;
                var number = long.TryParse(kind, CultureInfo.InvariantCulture, out var digits)
                    ? digits
                    : _numbers.TryGetValue(kind, out var named)
                        ? named
                        : throw at.Error($"{kind} is the kind of a number, and is not a named constant known here to be a whole number.");
                if (literal.Type == DataType.DoublePrecision)
                {
                    throw at.Error($"The number {literal.Text} has an exponent of double precision and a kind as well; it has one or the other.");
                }

                // A real of kind eight is written with the exponent of
                // double precision, which is how the rest knows one.
                return GetType(literal.Type, number, at) == DataType.DoublePrecision
                    ? new Expression.Literal(DataType.DoublePrecision, literal.Text.Contains('E', StringComparison.Ordinal) ? literal.Text.Replace('E', 'D') : literal.Text + "D0")
                    : new Expression.Literal(literal.Type, literal.Text);

            case Expression.Reference { Identifier: "KIND" or "SELECTED_REAL_KIND" or "SELECTED_INT_KIND" } inquiry when !_types.ContainsKey(inquiry.Identifier):
                _hasLowered = true;
                return new Expression.Literal(DataType.Integer, Evaluate(inquiry, at).ToString(CultureInfo.InvariantCulture));

            // A conversion to a kind is the conversion of FORTRAN 77 to
            // the type of that kind.
            case Expression.Reference { Identifier: "REAL" or "INT" or "CMPLX" } conversion
                when !_types.ContainsKey(conversion.Identifier) && TrySplitKind(conversion) is var (arguments, given):
                _hasLowered = true;
                var written = conversion.Identifier switch
                {
                    "REAL" => DataType.Real,
                    "INT" => DataType.Integer,
                    _ => DataType.Complex,
                };
                var name = GetType(written, Evaluate(given, at), at) switch
                {
                    DataType.DoublePrecision => "DBLE",
                    DataType.DoubleComplex => "DCMPLX",
                    _ => conversion.Identifier,
                };
                return new Expression.Reference(name, [.. arguments.Select(argument => SyntaxRewriter.Rewrite(argument, inner => TryLower(inner, at)))]);

            default:
                return null;
        }
    }

    // The arguments of a conversion without its kind, and the kind, where
    // it has one: given by name, or after as many arguments as the
    // conversion takes without one.
    private static (IReadOnlyList<Expression> Arguments, Expression Kind)? TrySplitKind(Expression.Reference conversion)
    {
        if (conversion.Arguments.Count > 1 && conversion.Arguments[^1] is Expression.NamedArgument { Keyword: "KIND" } named)
        {
            return ([.. conversion.Arguments.Take(conversion.Arguments.Count - 1)], named.Value);
        }

        var most = conversion.Identifier == "CMPLX" ? 2 : 1;
        return conversion.Arguments.Count == most + 1 && conversion.Arguments[^1] is not Expression.NamedArgument
            ? ([.. conversion.Arguments.Take(most)], conversion.Arguments[^1])
            : null;
    }

    private long Evaluate(Expression expression, SourceLocation at) =>
        TryEvaluate(expression, at) ?? throw at.Error("A kind is a whole number known when translating: a number, a named constant given one, or what KIND or SELECTED_REAL_KIND gives.");

    private long? TryEvaluate(Expression expression, SourceLocation at)
    {
        switch (expression)
        {
            case Expression.Literal { Type: DataType.Integer, Kind: null } literal:
                return long.TryParse(literal.Text, CultureInfo.InvariantCulture, out var value) ? value : null;
            case Expression.Name name:
                return _numbers.TryGetValue(name.Identifier, out var known) ? known : null;
            case Expression.Parenthesized parenthesized:
                return TryEvaluate(parenthesized.Inner, at);
            case Expression.Unary { Operator: UnaryOperator.Minus } minus:
                return -TryEvaluate(minus.Operand, at);
            case Expression.Unary { Operator: UnaryOperator.Plus } plus:
                return TryEvaluate(plus.Operand, at);
            case Expression.Binary { Operator: BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply } binary:
                if (TryEvaluate(binary.Left, at) is not { } left || TryEvaluate(binary.Right, at) is not { } right)
                {
                    return null;
                }

                return binary.Operator switch
                {
                    BinaryOperator.Add => left + right,
                    BinaryOperator.Subtract => left - right,
                    _ => left * right,
                };
            case Expression.Reference { Identifier: "KIND", Arguments: [var argument] }:
                return GetKind(argument, at);
            case Expression.Reference { Identifier: "SELECTED_REAL_KIND", Arguments: [var precision, ..] }:
                // Six digits are single precision's and fifteen double
                // precision's; more has no type here.
                return TryEvaluate(precision, at) switch
                {
                    null => null,
                    <= 6 => 4,
                    <= 15 => 8,
                    var digits => throw at.Error($"SELECTED_REAL_KIND asks for {digits} digits, and no type here has more than 15."),
                };
            case Expression.Reference { Identifier: "SELECTED_INT_KIND", Arguments: [var range] }:
                return TryEvaluate(range, at) switch
                {
                    null => null,
                    <= 9 => 4,
                    var digits => throw at.Error($"SELECTED_INT_KIND asks for {digits} digits, and the whole number here has 9."),
                };
            default:
                return null;
        }
    }

    // The kind of a value: of a number as it is written, and of a name
    // as it was declared.
    private long? GetKind(Expression value, SourceLocation at) => value switch
    {
        Expression.Literal { Kind: { } kind } => long.TryParse(kind, CultureInfo.InvariantCulture, out var digits) ? digits : _numbers.GetValueOrDefault(kind, 0) is > 0 and var named ? named : null,
        Expression.Literal { Type: DataType.DoublePrecision } => 8,
        Expression.Literal { Type: DataType.Real or DataType.Integer or DataType.Logical } => 4,
        Expression.ComplexLiteral complex => Math.Max(GetKind(complex.Real, at) ?? 4, GetKind(complex.Imaginary, at) ?? 4),
        Expression.Unary unary => GetKind(unary.Operand, at),
        Expression.Parenthesized parenthesized => GetKind(parenthesized.Inner, at),
        Expression.Name name when _types.TryGetValue(name.Identifier, out var type) => type is DataType.DoublePrecision or DataType.DoubleComplex ? 8 : 4,
        _ => throw at.Error("KIND is taken of a number as it is written or of a name declared before; of any other value it is not handled yet."),
    };
}
