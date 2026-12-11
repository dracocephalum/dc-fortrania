using System.Globalization;
using System.Text;

namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// Writes an expression of the program tree as C#. It chooses spelling and
/// parentheses and nothing else: what is computed, and in what order, is
/// the tree's.
/// </summary>
internal static class CSharpExpressionWriter
{
    /// <summary>Writes an expression.</summary>
    public static string Write(TreeExpression node)
    {
        switch (node)
        {
            case TreeExpression.Integer integer:
                return integer.Value.ToString(CultureInfo.InvariantCulture);
            case TreeExpression.Number number:
                return number.Value.ToCSharpLiteral();
            case TreeExpression.Null:
                return "null";
            case TreeExpression.Character character:
                return $"'{character.Value}'";
            case TreeExpression.StackAllocation taken:
                return string.Create(CultureInfo.InvariantCulture, $"stackalloc {taken.Type}[{taken.Count}]") + (taken.IsZeroed ? " { 0 }" : string.Empty);
            case TreeExpression.FrameAllocation taken:
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"({taken.Type}*)_context.DynamicLayoutArena.Take({WriteAt(taken.Count, Level.Multiplicative)} * {taken.ElementBytes})");
            case TreeExpression.Local local:
                return local.Name;
            case TreeExpression.Utf8 text:
                return text.Text.ToUtf8Literal();
            case TreeExpression.AddressOf address:
                return "&" + WriteAt(address.Operand, Level.Unary);
            case TreeExpression.Dereference dereference:
                return "*" + WriteAt(dereference.Address, Level.Unary);
            case TreeExpression.Indexed indexed:
                return $"{WriteAt(indexed.Address, Level.Primary)}[{Write(indexed.Offset)}]";
            case TreeExpression.Unary { Operator: TreeExpression.Operation.Not } not:
                return "!" + WriteAt(not.Operand, Level.Unary);
            case TreeExpression.Unary { Operator: TreeExpression.Operation.Complement } complement:
                return "~" + WriteAt(complement.Operand, Level.Unary);
            case TreeExpression.Unary negation:
                // Two minus signs side by side would read as a decrement.
                var negated = WriteAt(negation.Operand, Level.Unary);
                return negated.StartsWith('-') ? $"-({negated})" : "-" + negated;
            case TreeExpression.Binary { Operator: TreeExpression.Operation.BitAnd or TreeExpression.Operation.BitOr or TreeExpression.Operation.BitXor } bits:
                // Where these bind among the other operators is seldom
                // remembered rightly, so each operand that is itself an
                // operation is put in parentheses.
                return $"{WriteAt(bits.Left, Level.Unary)} {Spell(bits.Operator)} {WriteAt(bits.Right, Level.Unary)}";
            case TreeExpression.Binary binary:
                // The right side is held one level tighter, so that what
                // the tree groups to the right stays grouped: a - (b - c).
                var level = GetLevel(binary);
                return $"{WriteAt(binary.Left, level)} {Spell(binary.Operator)} {WriteAt(binary.Right, level + 1)}";
            case TreeExpression.Sum sum:
                return WriteSum(sum);
            case TreeExpression.Product product:
                return string.Join(" * ", product.Factors.Select(factor => WriteAt(factor, Level.Multiplicative)));
            case TreeExpression.Conditional conditional:
                return $"{WriteAt(conditional.Condition, Level.Or)} ? {Write(conditional.WhenTrue)} : {Write(conditional.WhenFalse)}";
            case TreeExpression.Converted converted:
                // After a type that is a name and no keyword, C# reads a
                // sign or a star as an operator between two values, so what
                // is converted to such a type stands in parentheses.
                var isNamed = char.IsUpper(converted.Type[0]) && !converted.Type.EndsWith('*');
                return $"({converted.Type}){WriteAt(converted.Operand, isNamed ? Level.Primary : Level.Unary)}";
            case TreeExpression.Call call:
                return $"{call.Method}({string.Join(", ", call.Arguments.Select(Write))})";
            case TreeExpression.MemberCall member:
                return $"{WriteAt(member.Target, Level.Primary)}.{member.Method}({string.Join(", ", member.Arguments.Select(Write))})";
            case TreeExpression.New made:
                return $"new {made.Type}({string.Join(", ", made.Arguments.Select(Write))})";
            case TreeExpression.NamedArgument named:
                return $"{named.Name}: {Write(named.Value)}";
            case TreeExpression.Bytes bytes:
                return $"new({Write(bytes.Address)}, {Write(bytes.Length)})";
            case TreeExpression.Invoke invoke:
                return $"{WriteAt(invoke.Target, Level.Primary)}({string.Join(", ", invoke.Arguments.Select(Write))})";
            case TreeExpression.Grouped grouped:
                return $"({Write(grouped.Inner)})";
            case TreeExpression.Noted noted:
                // A note may hold anything but what would end it.
                return $"{Write(noted.Inner)} /* {noted.Note.Replace("*/", "* /", StringComparison.Ordinal)} */";

            default:
                throw new ArgumentOutOfRangeException(nameof(node));
        }
    }

    /// <summary>Writes an expression where one that binds at least so strongly is needed, in parentheses when it binds less.</summary>
    public static string WriteAt(TreeExpression node, Level needed) => GetLevel(node) >= needed ? Write(node) : $"({Write(node)})";

    /// <summary>Says how strongly an expression binds as it is written.</summary>
    public static Level GetLevel(TreeExpression node) => node switch
    {
        // A negative number is written with its sign, which is an operator.
        TreeExpression.Integer { Value: < 0 } => Level.Unary,
        TreeExpression.AddressOf or TreeExpression.Dereference or TreeExpression.Unary or TreeExpression.Converted => Level.Unary,
        TreeExpression.Binary binary => binary.Operator switch
        {
            TreeExpression.Operation.Multiply or TreeExpression.Operation.Divide or TreeExpression.Operation.Remainder => Level.Multiplicative,
            TreeExpression.Operation.Add or TreeExpression.Operation.Subtract => Level.Additive,
            TreeExpression.Operation.Equal or TreeExpression.Operation.NotEqual => Level.Equality,
            TreeExpression.Operation.And => Level.And,

            // They bind more strongly than the conditional operators and
            // less than a comparison; the weaker of the two is safe.
            TreeExpression.Operation.BitAnd or TreeExpression.Operation.BitOr or TreeExpression.Operation.BitXor => Level.And,
            TreeExpression.Operation.Or => Level.Or,
            _ => Level.Relational,
        },
        TreeExpression.Sum => Level.Additive,
        TreeExpression.Product => Level.Multiplicative,
        TreeExpression.Conditional => Level.Conditional,
        TreeExpression.Noted noted => GetLevel(noted.Inner),

        _ => Level.Primary,
    };

    // A term that is added may itself be a sum, and one that is taken away
    // may not, or its own signs would turn.
    private static string WriteSum(TreeExpression.Sum sum)
    {
        var text = new StringBuilder(WriteAt(sum.Terms[0].Value, Level.Additive));
        foreach (var term in sum.Terms.Skip(1))
        {
            text.Append(term.IsSubtracted ? " - " : " + ");
            text.Append(WriteAt(term.Value, term.IsSubtracted ? Level.Multiplicative : Level.Additive));
        }

        return text.ToString();
    }

    private static string Spell(TreeExpression.Operation operation) => operation switch
    {
        TreeExpression.Operation.Add => "+",
        TreeExpression.Operation.Subtract => "-",
        TreeExpression.Operation.Multiply => "*",
        TreeExpression.Operation.Divide => "/",
        TreeExpression.Operation.Remainder => "%",
        TreeExpression.Operation.BitAnd => "&",
        TreeExpression.Operation.BitOr => "|",
        TreeExpression.Operation.BitXor => "^",
        TreeExpression.Operation.Equal => "==",
        TreeExpression.Operation.NotEqual => "!=",
        TreeExpression.Operation.Less => "<",
        TreeExpression.Operation.LessOrEqual => "<=",
        TreeExpression.Operation.Greater => ">",
        TreeExpression.Operation.GreaterOrEqual => ">=",
        TreeExpression.Operation.And => "&&",
        TreeExpression.Operation.Or => "||",
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };
}
