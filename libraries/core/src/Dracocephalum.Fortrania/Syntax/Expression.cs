namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// An expression as written in the source. The node types are nested here and
/// nothing else can derive from this type, so a <see langword="switch"/> over
/// them is complete.
/// </summary>
/// <remarks>
/// A node records syntax only. <see cref="Reference"/> in particular is a name
/// followed by a parenthesized list, which FORTRAN writes the same way for a
/// function call and for an array element.
/// </remarks>
internal abstract record Expression
{
    private Expression()
    {
    }

    /// <summary>A constant.</summary>
    /// <param name="Type">Its type.</param>
    /// <param name="Text">Its text as normalized by the lexer; a character constant keeps its quotes.</param>
    public sealed record Literal(DataType Type, string Text) : Expression
    {
        /// <summary>
        /// Gets a value indicating whether the constant was written as a
        /// Hollerith constant, a count, an <c>H</c> and its characters. It
        /// is a character constant of those characters wherever one may
        /// stand, and where a number is wanted, in <c>DATA</c>, in an
        /// assignment and as an argument, it is its characters as they
        /// lie in memory.
        /// </summary>
        public bool IsHollerith { get; init; }

        /// <summary>
        /// Gets the kind written after a number and an underscore,
        /// <c>0.5_WP</c> or <c>1_4</c>: a name or digits, in upper case;
        /// nothing where none is written. It stands only until kinds
        /// are written as the types they name.
        /// </summary>
        public string? Kind { get; init; }
    }

    /// <summary>A complex constant: two numbers in parentheses, <c>(1.0, -2.0)</c>.</summary>
    /// <param name="Real">The real part: a literal that is a number, with or without a sign.</param>
    /// <param name="Imaginary">The imaginary part, of the same shape.</param>
    public sealed record ComplexLiteral(Expression Real, Expression Imaginary) : Expression;

    /// <summary>A name standing alone: a variable, a named constant, or an array or function passed whole.</summary>
    /// <param name="Identifier">The name, in upper case.</param>
    public sealed record Name(string Identifier) : Expression;

    /// <summary>A name followed by a parenthesized list: a function call or an array element.</summary>
    /// <param name="Identifier">The name, in upper case.</param>
    /// <param name="Arguments">The expressions in the list, which may be empty.</param>
    public sealed record Reference(string Identifier, IReadOnlyList<Expression> Arguments) : Expression;

    /// <summary>A substring of a character variable or array element.</summary>
    /// <param name="Target">What the substring is taken from: a <see cref="Name"/> or a <see cref="Reference"/>.</param>
    /// <param name="First">The position of the first character, or <see langword="null"/> when omitted.</param>
    /// <param name="Last">The position of the last character, or <see langword="null"/> when omitted.</param>
    public sealed record Substring(Expression Target, Expression? First, Expression? Last) : Expression;

    /// <summary>
    /// A run of subscripts in place of one, <c>2:N</c> or <c>:</c> or
    /// <c>1:N:2</c>, which makes of an array a section of it. It stands
    /// only among the arguments of a <see cref="Reference"/>, and only
    /// until the statements over arrays are written as loops: nothing
    /// after that meets one.
    /// </summary>
    /// <param name="First">The first subscript, or <see langword="null"/> when omitted: the lower bound.</param>
    /// <param name="Last">The last subscript, or <see langword="null"/> when omitted: the upper bound.</param>
    /// <param name="Step">How far one subscript is from the next, or <see langword="null"/> when omitted: one.</param>
    public sealed record Range(Expression? First, Expression? Last, Expression? Step) : Expression;

    /// <summary>
    /// An array written out, <c>(/ 1, 2, 3 /)</c>: an array of one
    /// dimension with these values. Like a <see cref="Range"/> it stands
    /// only until the statements over arrays are written as loops.
    /// </summary>
    /// <param name="Items">The values, in order.</param>
    public sealed record ArrayConstructor(IReadOnlyList<Expression> Items) : Expression;

    /// <summary>
    /// An argument given by the name of what it is for,
    /// <c>CMPLX ( X, Y, KIND=WP )</c>. It stands only among the arguments
    /// of a <see cref="Reference"/>.
    /// </summary>
    /// <param name="Keyword">The name, in upper case.</param>
    /// <param name="Value">The argument.</param>
    public sealed record NamedArgument(string Keyword, Expression Value) : Expression;

    /// <summary>An operator applied to one operand.</summary>
    /// <param name="Operator">The operator.</param>
    /// <param name="Operand">Its operand.</param>
    public sealed record Unary(UnaryOperator Operator, Expression Operand) : Expression;

    /// <summary>An operator applied to two operands.</summary>
    /// <param name="Operator">The operator.</param>
    /// <param name="Left">The left operand.</param>
    /// <param name="Right">The right operand.</param>
    public sealed record Binary(BinaryOperator Operator, Expression Left, Expression Right) : Expression;

    /// <summary>
    /// An expression in parentheses. It is kept as a node because FORTRAN
    /// requires a parenthesized expression to be evaluated as written, which
    /// matters for floating-point results.
    /// </summary>
    /// <param name="Inner">The expression inside.</param>
    public sealed record Parenthesized(Expression Inner) : Expression;
}
