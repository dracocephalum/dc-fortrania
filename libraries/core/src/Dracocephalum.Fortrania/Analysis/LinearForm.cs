using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// A whole-number expression as a number and so many times each thing in
/// it that is not one: enough to see that <c>I - (I - 1)</c> is one
/// whatever <c>I</c> is. It is what tells how far one subscript is from
/// another, and whether two sections have as many elements, where the
/// bounds are not numbers.
/// </summary>
/// <remarks>
/// Sums, differences, signs, parentheses and a product with a number are
/// taken apart. Anything else is one thing, told from another by how it
/// is written, <see cref="ExpressionKey"/>: two written differently may
/// have one value, and are then not seen to.
/// </remarks>
internal sealed class LinearForm
{
    private readonly Dictionary<string, long> _terms;

    private LinearForm(long constant, Dictionary<string, long> terms)
    {
        Constant = constant;
        _terms = terms;
    }

    /// <summary>Gets the number in the expression that multiplies nothing.</summary>
    public long Constant { get; }

    /// <summary>Gets a value indicating whether the expression is that number and nothing else.</summary>
    public bool IsConstant => _terms.Count == 0;

    /// <summary>Takes an expression apart.</summary>
    /// <param name="expression">The expression, of whole numbers.</param>
    /// <param name="constants">What gives the value of a named constant.</param>
    /// <param name="line">The line the expression is on, for the constants.</param>
    public static LinearForm Make(Expression expression, ConstantEvaluator constants, int line)
    {
        switch (expression)
        {
            case Expression.Parenthesized parenthesized:
                return Make(parenthesized.Inner, constants, line);
            case Expression.Unary { Operator: UnaryOperator.Plus } plus:
                return Make(plus.Operand, constants, line);
            case Expression.Unary { Operator: UnaryOperator.Minus } minus:
                return Make(minus.Operand, constants, line).Scale(-1);
            case Expression.Binary { Operator: BinaryOperator.Add } sum:
                return Make(sum.Left, constants, line).Add(Make(sum.Right, constants, line), 1);
            case Expression.Binary { Operator: BinaryOperator.Subtract } difference:
                return Make(difference.Left, constants, line).Add(Make(difference.Right, constants, line), -1);
            case Expression.Binary { Operator: BinaryOperator.Multiply } product:
                var left = Make(product.Left, constants, line);
                var right = Make(product.Right, constants, line);
                if (left.IsConstant)
                {
                    return right.Scale(left.Constant);
                }

                if (right.IsConstant)
                {
                    return left.Scale(right.Constant);
                }

                break;
        }

        return constants.TryEvaluate(expression, line) is Constant.Integer number
            ? new LinearForm(number.Value, [])
            : new LinearForm(0, new Dictionary<string, long>(StringComparer.Ordinal) { [ExpressionKey.Of(expression)] = 1 });
    }

    /// <summary>Gives this less another.</summary>
    /// <param name="other">What is taken away.</param>
    public LinearForm Subtract(LinearForm other) => Add(other, -1);

    private LinearForm Scale(long factor)
    {
        var terms = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (key, count) in _terms)
        {
            if (count * factor != 0)
            {
                terms[key] = count * factor;
            }
        }

        return new LinearForm(Constant * factor, terms);
    }

    private LinearForm Add(LinearForm other, long sign)
    {
        var terms = new Dictionary<string, long>(_terms, StringComparer.Ordinal);
        foreach (var (key, count) in other._terms)
        {
            var sum = terms.GetValueOrDefault(key) + (count * sign);
            if (sum == 0)
            {
                terms.Remove(key);
            }
            else
            {
                terms[key] = sum;
            }
        }

        return new LinearForm(Constant + (other.Constant * sign), terms);
    }
}
