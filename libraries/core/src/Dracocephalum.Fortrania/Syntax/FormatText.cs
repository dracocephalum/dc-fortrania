namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Tells a <c>FORMAT</c> statement from its text, before the lexer reads
/// it. What stands between the parentheses of a format is no expression:
/// after a count and an <c>H</c> any character may follow, and the lexer
/// would stumble on it or take a blank out of it.
/// </summary>
internal static class FormatText
{
    private const string Keyword = "FORMAT";

    /// <summary>Reads a statement's text as a <c>FORMAT</c> statement, if it is one.</summary>
    /// <param name="statement">The statement field, as the reader joined it.</param>
    /// <param name="format">The format, from its opening parenthesis to its closing one, as written.</param>
    /// <returns>
    /// Whether the text is <c>FORMAT</c>, a list in parentheses and nothing
    /// more. An assignment to an element of an array named FORMAT is not:
    /// something follows its parenthesis.
    /// </returns>
    public static bool TryRead(string statement, out string format)
    {
        ArgumentNullException.ThrowIfNull(statement);
        format = string.Empty;

        // The keyword, whose letters blanks may stand between.
        var position = 0;
        foreach (var letter in Keyword)
        {
            position = SkipBlanks(statement, position);
            if (position >= statement.Length || char.ToUpperInvariant(statement[position]) != letter)
            {
                return false;
            }

            position++;
        }

        var start = SkipBlanks(statement, position);
        if (start >= statement.Length || statement[start] != '(')
        {
            return false;
        }

        var end = FindClosing(statement, start);
        if (end < 0 || SkipBlanks(statement, end + 1) < statement.Length)
        {
            return false;
        }

        format = statement[start..(end + 1)];
        return true;
    }

    private static int SkipBlanks(string text, int position)
    {
        while (position < text.Length && text[position] == ' ')
        {
            position++;
        }

        return position;
    }

    // The parenthesis that closes the one at start, or -1. A parenthesis
    // in a character constant or among the characters after an H is none.
    private static int FindClosing(string text, int start)
    {
        var depth = 0;
        var position = start;
        while (position < text.Length)
        {
            var character = text[position];
            if (character is '\'' or '"')
            {
                // To the closing mark; two of the mark inside stand for
                // one, and are passed as a constant that ends and another
                // that begins.
                position = text.IndexOf(character, position + 1);
                if (position < 0)
                {
                    return -1;
                }
            }
            else if (char.IsAsciiDigit(character) && StartsCount(text, position))
            {
                var count = 0;
                while (position < text.Length && (char.IsAsciiDigit(text[position]) || text[position] == ' ') && count < 100_000)
                {
                    count = text[position] == ' ' ? count : (count * 10) + (text[position] - '0');
                    position++;
                }

                if (position < text.Length && text[position] is 'H' or 'h')
                {
                    // The characters counted, whatever they are.
                    position += count;
                }
                else
                {
                    continue;
                }
            }
            else if (character == '(')
            {
                depth++;
            }
            else if (character == ')' && --depth == 0)
            {
                return position;
            }

            position++;
        }

        return -1;
    }

    // Whether the digits here can be the count before an H: they follow a
    // parenthesis, a comma, a slash or a colon, or an X or a P, after which
    // a comma may be left out. Elsewhere they are a width, as in 2I5.
    private static bool StartsCount(string text, int position)
    {
        var before = position - 1;
        while (before >= 0 && text[before] == ' ')
        {
            before--;
        }

        return before >= 0 && text[before] is '(' or ',' or '/' or ':' or 'X' or 'x' or 'P' or 'p';
    }
}
