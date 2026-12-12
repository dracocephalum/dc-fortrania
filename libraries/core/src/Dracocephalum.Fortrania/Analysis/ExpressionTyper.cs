using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Works out the type of an expression of one program unit, checking on the
/// way that every operator and function is given operands it can take.
/// </summary>
internal sealed class ExpressionTyper
{
    private readonly SymbolTable _table;
    private readonly Dictionary<string, int> _statementFunctionArguments;

    /// <summary>Initializes a new instance of the <see cref="ExpressionTyper"/> class.</summary>
    /// <param name="table">The names of the program unit the expressions belong to.</param>
    public ExpressionTyper(SymbolTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        _table = table;
        _statementFunctionArguments = table.StatementFunctions
            .Select(function => (Expression.Reference)((Statement.Assignment)function.Statement).Target)
            .ToDictionary(target => target.Identifier, target => target.Arguments.Count, StringComparer.Ordinal);
    }

    /// <summary>Works out the type of <paramref name="expression"/>.</summary>
    /// <param name="expression">An expression of the program unit.</param>
    /// <param name="line">The line its statement starts on, for an error message.</param>
    /// <param name="includeFile">The include file that line is in, or <see langword="null"/>.</param>
    /// <returns>The type of the expression's value.</returns>
    /// <exception cref="FortranAnalysisException">
    /// An operand has a type its operator or function cannot take, a name is
    /// not a value, or an array or function is given the wrong number of
    /// subscripts or arguments.
    /// </exception>
    public DataType ResolveType(Expression expression, int line, string? includeFile = null)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return ResolveType(expression, new SourceLocation(line, includeFile));
    }

    internal DataType ResolveType(Expression expression, SourceLocation at) => expression switch
    {
        Expression.Literal { Kind: { } kind } => throw at.Error($"A number of the kind {kind} stands where a kind is not handled yet."),
        Expression.Literal literal => literal.Type,
        Expression.ComplexLiteral complex => ResolveComplexLiteralType(complex, at),
        Expression.Name name => ResolveNameType(name, at),
        Expression.Reference reference => ResolveReferenceType(reference, at),
        Expression.Substring substring => ResolveSubstringType(substring, at),
        Expression.Unary unary => ResolveUnaryType(unary, at),
        Expression.Binary binary => ResolveBinaryType(binary, at),
        Expression.Parenthesized parenthesized => ResolveType(parenthesized.Inner, at),
        Expression.NamedArgument named => throw at.Error($"An argument given by name, {named.Keyword}=, is not handled yet, but for the kind of a conversion."),
        Expression.Range => throw at.Error("A section of an array stands where it is not handled yet."),
        Expression.ArrayConstructor => throw at.Error("An array constructor stands where it is not handled yet; it is taken in an assignment over arrays and as an argument of a CALL."),
        _ => throw new ArgumentOutOfRangeException(nameof(expression)),
    };

    /// <summary>
    /// Types an actual argument, which unlike any other expression may be the
    /// bare name of a procedure; that has no type and gives <see langword="null"/>.
    /// </summary>
    internal DataType? ResolveArgumentType(Expression argument, SourceLocation at)
    {
        if (argument is Expression.Name name
            && Find(name.Identifier, at).Kind is not (SymbolKind.Variable or SymbolKind.Constant or SymbolKind.StatementFunction))
        {
            return null;
        }

        return ResolveType(argument, at);
    }

    private static string Describe(DataType type) => type switch
    {
        DataType.Integer => "an integer",
        DataType.Real => "a real",
        DataType.DoublePrecision => "a double precision value",
        DataType.Complex => "a complex value",
        DataType.DoubleComplex => "a double precision complex value",
        DataType.Logical => "a logical value",
        _ => "a character value",
    };

    private Symbol Find(string name, SourceLocation at) =>
        _table.Find(name) ?? throw at.Error($"{name} is not a name of this program unit.");

    private DataType ResolveNameType(Expression.Name name, SourceLocation at)
    {
        var symbol = Find(name.Identifier, at);
        if (symbol.Kind is not (SymbolKind.Variable or SymbolKind.Constant))
        {
            throw at.Error($"{symbol.Name} is used as a value, and it is not a variable or a constant.");
        }

        return symbol.Type!.Type;
    }

    private DataType ResolveReferenceType(Expression.Reference reference, SourceLocation at)
    {
        var symbol = Find(reference.Identifier, at);
        var count = reference.Arguments.Count;

        switch (symbol.Kind)
        {
            case SymbolKind.Variable when symbol.IsArray:
                if (count != symbol.Dimensions.Count)
                {
                    throw at.Error($"{symbol.Name} has {symbol.Dimensions.Count} dimensions and is given {count} subscripts.");
                }

                foreach (var subscript in reference.Arguments)
                {
                    Expect(subscript, DataType.Integer, $"A subscript of {symbol.Name}", at);
                }

                return symbol.Type!.Type;

            case SymbolKind.StatementFunction:
                if (count != _statementFunctionArguments[symbol.Name])
                {
                    throw at.Error($"{symbol.Name} takes {_statementFunctionArguments[symbol.Name]} arguments and is given {count}.");
                }

                foreach (var argument in reference.Arguments)
                {
                    ResolveType(argument, at);
                }

                return symbol.Type!.Type;

            case SymbolKind.ExternalFunction:
                foreach (var argument in reference.Arguments)
                {
                    ResolveArgumentType(argument, at);
                }

                return symbol.Type!.Type;

            case SymbolKind.IntrinsicFunction:
                return ResolveIntrinsicType(reference, at);

            default:
                throw at.Error($"{symbol.Name} is given arguments or subscripts, and it is neither an array nor a function.");
        }
    }

    private DataType ResolveIntrinsicType(Expression.Reference reference, SourceLocation at)
    {
        var intrinsic = Intrinsics.Find(reference.Identifier)!;
        var count = reference.Arguments.Count;
        if (count < intrinsic.MinimumArguments || count > intrinsic.MaximumArguments)
        {
            throw at.Error($"{intrinsic.Name} is given {count} arguments, which it cannot take.");
        }

        // What it gives is an array, which is taken only where a
        // statement over arrays has room for one.
        if (intrinsic.Name == "TRANSFER")
        {
            throw at.Error("TRANSFER stands where it is not handled yet; it is taken in an assignment over arrays and as an argument of a CALL.");
        }

        var first = ResolveType(reference.Arguments[0], at);
        if (Array.IndexOf(intrinsic.Accepts, first) < 0)
        {
            throw at.Error($"{intrinsic.Name} is given {Describe(first)}, which it cannot take.");
        }

        // A function over a section has the section's first element,
        // and after it two whole numbers that say where the rest lie.
        if (Intrinsics.IsOverArray(intrinsic.Name))
        {
            Expect(reference.Arguments[1], DataType.Integer, $"The number of elements {intrinsic.Name} looks at", at);
            Expect(reference.Arguments[2], DataType.Integer, $"The distance between the elements {intrinsic.Name} looks at", at);
            return intrinsic.Result ?? first;
        }

        for (var index = 1; index < count; index++)
        {
            var next = ResolveType(reference.Arguments[index], at);
            if (next != first)
            {
                throw at.Error($"The arguments of {intrinsic.Name} differ in type: {Describe(first)} and {Describe(next)}.");
            }
        }

        // The generic functions that give a part of a complex value, or its
        // size, give it in the precision of that value.
        if (first.IsComplex() && intrinsic.Name is "ABS" or "AIMAG" or "REAL")
        {
            return first == DataType.Complex ? DataType.Real : DataType.DoublePrecision;
        }

        return intrinsic.Result ?? first;
    }

    private DataType ResolveSubstringType(Expression.Substring substring, SourceLocation at)
    {
        Expect(substring.Target, DataType.Character, "What a substring is taken of", at);

        if (substring.First is not null)
        {
            Expect(substring.First, DataType.Integer, "The start of a substring", at);
        }

        if (substring.Last is not null)
        {
            Expect(substring.Last, DataType.Integer, "The end of a substring", at);
        }

        return DataType.Character;
    }

    private DataType ResolveUnaryType(Expression.Unary unary, SourceLocation at)
    {
        var operand = ResolveType(unary.Operand, at);

        if (unary.Operator == UnaryOperator.Not)
        {
            return operand == DataType.Logical
                ? DataType.Logical
                : throw at.Error($".NOT. is applied to {Describe(operand)}.");
        }

        return operand.IsNumeric()
            ? operand
            : throw at.Error($"A sign is applied to {Describe(operand)}.");
    }

    private DataType ResolveBinaryType(Expression.Binary binary, SourceLocation at)
    {
        var left = ResolveType(binary.Left, at);
        var right = ResolveType(binary.Right, at);

        FortranAnalysisException Mismatch() =>
            at.Error($"{binary.Operator} cannot combine {Describe(left)} with {Describe(right)}.");

        switch (binary.Operator)
        {
            case BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply or BinaryOperator.Divide or BinaryOperator.Power:
                return Promote(left, right) ?? throw Mismatch();

            case BinaryOperator.Concatenate:
                return left == DataType.Character && right == DataType.Character ? DataType.Character : throw Mismatch();

            case BinaryOperator.Equal or BinaryOperator.NotEqual:
                return (left == DataType.Character && right == DataType.Character) || Promote(left, right) is not null
                    ? DataType.Logical
                    : throw Mismatch();

            case BinaryOperator.LessThan or BinaryOperator.LessOrEqual or BinaryOperator.GreaterThan or BinaryOperator.GreaterOrEqual:
                var ordered = (left == DataType.Character && right == DataType.Character)
                    || (Promote(left, right) is { } common && !common.IsComplex());
                return ordered ? DataType.Logical : throw Mismatch();

            default:
                return left == DataType.Logical && right == DataType.Logical ? DataType.Logical : throw Mismatch();
        }
    }

    // The type two numeric operands are brought to, or null when they cannot
    // be combined: the later of the two as the types are listed, but that a
    // complex value and one of double precision meet as a complex value of
    // double precision, which loses nothing of either.
    private static DataType? Promote(DataType left, DataType right)
    {
        if (!left.IsNumeric() || !right.IsNumeric())
        {
            return null;
        }

        var wider = left > right ? left : right;
        var narrower = left > right ? right : left;
        return wider == DataType.Complex && narrower == DataType.DoublePrecision ? DataType.DoubleComplex : wider;
    }

    // A complex constant is of double precision where either of its parts
    // is written so, which the compilers that have that type agree on.
    private DataType ResolveComplexLiteralType(Expression.ComplexLiteral complex, SourceLocation at)
    {
        // A part that is a name is a named constant that is a number.
        bool IsDouble(Expression part) => part switch
        {
            Expression.Unary signed => IsDouble(signed.Operand),
            Expression.Name name => Find(name.Identifier, at) is { Kind: SymbolKind.Constant, Type.Type: DataType.Integer or DataType.Real or DataType.DoublePrecision } constant
                ? constant.Type.Type == DataType.DoublePrecision
                : throw at.Error($"{name.Identifier} is a part of a complex constant, and is not a named constant that is a number."),
            _ => part is Expression.Literal { Type: DataType.DoublePrecision },
        };

        return IsDouble(complex.Real) || IsDouble(complex.Imaginary) ? DataType.DoubleComplex : DataType.Complex;
    }

    private void Expect(Expression expression, DataType expected, string what, SourceLocation at)
    {
        var actual = ResolveType(expression, at);
        if (actual != expected)
        {
            throw at.Error($"{what} is {Describe(actual)}, and {Describe(expected)} is needed.");
        }
    }
}
