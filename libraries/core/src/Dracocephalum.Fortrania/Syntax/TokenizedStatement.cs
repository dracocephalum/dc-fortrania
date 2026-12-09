namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// A statement after lexing: the tokens the parser reads, over the text they
/// were cut from.
/// </summary>
/// <param name="Source">The statement as the reader produced it, for its label, line and comments.</param>
/// <param name="Text">
/// The statement text with every blank removed and every letter upper-cased,
/// except inside character constants, which are kept exactly as written.
/// Tokens index into this text, not into the source's.
/// </param>
/// <param name="Tokens">The tokens, in order.</param>
internal sealed record TokenizedStatement(
    FixedFormStatement Source,
    string Text,
    IReadOnlyList<Token> Tokens)
{
    /// <summary>Reads the characters a token spans.</summary>
    /// <param name="token">A token of this statement.</param>
    /// <returns>The token's text; for a character constant, with its quotes.</returns>
    public ReadOnlySpan<char> GetText(Token token) => Text.AsSpan(token.Start, token.Length);

    /// <summary>
    /// Splits a keyword off the front of the first token, which the lexer
    /// left joined to whatever followed it: <c>CALLFOO</c> becomes
    /// <c>CALL</c> and <c>FOO</c>, and <c>DO10I</c> becomes <c>DO</c>,
    /// <c>10</c> and <c>I</c>.
    /// </summary>
    /// <param name="length">The length of the keyword; at most the length of the first token, which is a name.</param>
    /// <returns>A statement over the same text, with the first token replaced by the pieces.</returns>
    public TokenizedStatement SplitKeyword(int length) => SplitKeyword(0, length);

    /// <summary>
    /// Splits a keyword off the front of the token at <paramref name="index"/>,
    /// for a keyword that is not the statement's first word, such as
    /// <c>FUNCTION</c> after a type.
    /// </summary>
    /// <param name="index">The index of the token to split, which is a name.</param>
    /// <param name="length">The length of the keyword; at most the length of that token.</param>
    /// <returns>A statement over the same text, with that token replaced by the pieces.</returns>
    public TokenizedStatement SplitKeyword(int index, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Tokens.Count);

        var first = Tokens[index];
        if (first.Kind != TokenKind.Name)
        {
            throw new InvalidOperationException("Only a name can have a keyword split off it.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, first.Length);

        var tokens = new List<Token>(Tokens.Count + 2);
        tokens.AddRange(Tokens.Take(index));
        tokens.Add(new Token(TokenKind.Name, first.Start, length));
        var rest = first.Start + length;
        var end = first.Start + first.Length;

        // What followed the keyword may open with a statement label.
        var digits = rest;
        while (digits < end && char.IsAsciiDigit(Text[digits]))
        {
            digits++;
        }

        if (digits > rest)
        {
            tokens.Add(new Token(TokenKind.IntegerLiteral, rest, digits - rest));
        }

        if (end > digits)
        {
            tokens.Add(new Token(TokenKind.Name, digits, end - digits));
        }

        tokens.AddRange(Tokens.Skip(index + 1));
        return this with { Tokens = tokens };
    }

    /// <summary>
    /// Takes apart a number that is a length and the start of the name
    /// after it: in <c>REAL*8 E1</c> the lexer, to which blanks mean
    /// nothing, reads <c>8E1</c>. The digits before the letter are the
    /// length, and what follows, with a name that comes directly after it,
    /// is the name.
    /// </summary>
    /// <param name="index">The index of the token to split, which is a real or a double precision constant.</param>
    /// <returns>A statement over the same text, with that token replaced by an integer and a name.</returns>
    public TokenizedStatement SplitLength(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Tokens.Count);

        var number = Tokens[index];
        var digits = 0;
        while (digits < number.Length && char.IsAsciiDigit(Text[number.Start + digits]))
        {
            digits++;
        }

        if (number.Kind is not (TokenKind.RealLiteral or TokenKind.DoubleLiteral) || digits == 0 || digits == number.Length || !char.IsAsciiLetter(Text[number.Start + digits]))
        {
            throw new InvalidOperationException("Only a number that is digits and then a letter can be a length and a name.");
        }

        var nameStart = number.Start + digits;
        var nameEnd = number.Start + number.Length;
        var next = index + 1;
        if (next < Tokens.Count && Tokens[next].Kind == TokenKind.Name && Tokens[next].Start == nameEnd)
        {
            nameEnd += Tokens[next].Length;
            next++;
        }

        var tokens = new List<Token>(Tokens.Count + 1);
        tokens.AddRange(Tokens.Take(index));
        tokens.Add(new Token(TokenKind.IntegerLiteral, number.Start, digits));
        tokens.Add(new Token(TokenKind.Name, nameStart, nameEnd - nameStart));
        tokens.AddRange(Tokens.Skip(next));
        return this with { Tokens = tokens };
    }
}
