namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Finds a Hollerith constant in a statement: a count, an <c>H</c>, and
/// so many characters after it that are text whatever they are, blanks
/// and marks among them. FORTRAN 77 keeps it in a format only and names
/// it elsewhere as what the standard before it had; the libraries of that
/// time pass one to a routine and give one as a value in <c>DATA</c>.
/// </summary>
/// <remarks>
/// Nothing marks where one begins: <c>4HABCD</c> is spelled as the end of
/// <c>REAL*4 HABCD</c> is. So one is taken only where a constant may
/// stand and a name may not go on: after an opening parenthesis, a comma,
/// a slash, an equals sign or an operator written between periods, and,
/// in a <c>DATA</c> statement alone, after the asterisk of a repeat
/// count.
/// </remarks>
internal static class HollerithConstant
{
    // A count of more digits than this is no count of characters in a line.
    private const int MostDigits = 5;

    /// <summary>Reads the count before an <c>H</c>, where the two begin a Hollerith constant.</summary>
    /// <param name="text">The text the <c>H</c> is in: a statement, or one line of it.</param>
    /// <param name="index">Where in <paramref name="text"/> the <c>H</c> is.</param>
    /// <param name="lastBefore">The last character that is no blank of the statement's lines before <paramref name="text"/>, or a blank where there is none.</param>
    /// <param name="isData">Whether the statement is a <c>DATA</c> statement, as <see cref="IsData"/> tells.</param>
    /// <returns>How many characters after the <c>H</c> are the constant's, or <see langword="null"/> where the <c>H</c> begins none.</returns>
    public static int? TryReadCount(ReadOnlySpan<char> text, int index, char lastBefore, bool isData)
    {
        var start = index;
        var digits = 0;
        var count = 0;
        var scale = 1;
        while (start > 0 && (char.IsAsciiDigit(text[start - 1]) || text[start - 1] == ' '))
        {
            start--;
            if (text[start] == ' ')
            {
                continue;
            }

            if (++digits > MostDigits)
            {
                return null;
            }

            count += (text[start] - '0') * scale;
            scale *= 10;
        }

        if (digits == 0 || count == 0)
        {
            return null;
        }

        var before = text[..start].TrimEnd();
        return (before.IsEmpty ? lastBefore : before[^1]) switch
        {
            '(' or ',' or '/' or '=' => count,
            '*' when isData => count,

            // The period that ends an operator, .EQ. say: nothing else
            // may follow a letter and come before a number.
            '.' when before.Length > 1 && char.IsAsciiLetter(before[^2]) => count,
            _ => null,
        };
    }

    /// <summary>Writes a Hollerith constant's characters as a character constant between apostrophes.</summary>
    /// <param name="characters">The characters after the <c>H</c>.</param>
    /// <returns>The constant, an apostrophe among its characters written twice.</returns>
    public static string ToCharacterConstant(ReadOnlySpan<char> characters) =>
        "'" + characters.ToString().Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>Tells whether a statement's text begins with <c>DATA</c>, blanks among its letters or not, in either case.</summary>
    /// <param name="statement">The statement, or its first line.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsData(ReadOnlySpan<char> statement)
    {
        var matched = 0;
        foreach (var character in statement)
        {
            if (character == ' ')
            {
                continue;
            }

            if (char.ToUpperInvariant(character) != "DATA"[matched])
            {
                return false;
            }

            if (++matched == 4)
            {
                return true;
            }
        }

        return false;
    }
}
