using System.Text;

namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Turns the physical lines of fixed-form FORTRAN 77 source into whole
/// statements, joining continuation lines and keeping every comment with the
/// statement it belongs to, so that a translation can carry the comments
/// across. It reads columns and nothing else; what a statement means is the
/// lexer's and the parser's business.
/// </summary>
internal static class FixedFormReader
{
    // Zero-based index of column 7, where the statement field starts.
    private const int StatementFieldIndex = 6;

    // Columns 1 to 5 hold the label.
    private const int LabelFieldLength = 5;

    private const char Apostrophe = '\'';
    private const char Quote = '"';

    /// <summary>Reads every line from <paramref name="reader"/> and groups the lines into statements.</summary>
    /// <param name="reader">The source text.</param>
    /// <returns>The statements and comments of the source.</returns>
    /// <exception cref="FortranFixedFormSyntaxException">The source breaks a rule of the fixed source form.</exception>
    public static FixedFormSource Read(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var statements = new List<FixedFormStatement>();
        var pendingComments = new List<string>();
        Builder? current = null;
        var lineNumber = 0;

        while (reader.ReadLine() is { } line)
        {
            lineNumber++;

            switch (FixedFormLine.Classify(line))
            {
                case FixedFormLineKind.Comment:
                    // A comment that begins with an exclamation mark after
                    // blanks is kept from the mark on, so that its first
                    // character is its marker as every other comment's is.
                    var comment = line.TrimEnd();
                    pendingComments.Add(comment.TrimStart() is ['!', ..] marked ? marked : comment);
                    break;

                case FixedFormLineKind.Initial:
                    if (current is not null)
                    {
                        statements.Add(current.Build());
                    }

                    current = new Builder(ParseLabel(line, lineNumber), lineNumber, pendingComments);
                    pendingComments = [];
                    current.Append(line);
                    break;

                case FixedFormLineKind.Continuation:
                    if (current is null)
                    {
                        throw new FortranFixedFormSyntaxException(lineNumber, "A continuation line has no statement to continue.");
                    }

                    // Comments seen since the previous line of this statement
                    // sit inside it, and stay with it.
                    current.InteriorComments.AddRange(pendingComments);
                    pendingComments.Clear();
                    current.Append(line);
                    break;
            }
        }

        if (current is not null)
        {
            statements.Add(current.Build());
        }

        return new FixedFormSource(statements, pendingComments);
    }

    private static int? ParseLabel(string line, int lineNumber)
    {
        var field = line.AsSpan(0, Math.Min(line.Length, LabelFieldLength));
        int? label = null;

        foreach (var character in field)
        {
            if (character == ' ')
            {
                continue;
            }

            if (!char.IsAsciiDigit(character))
            {
                throw new FortranFixedFormSyntaxException(lineNumber, $"The label field holds '{character}', which is not a digit.");
            }

            label = ((label ?? 0) * 10) + (character - '0');
        }

        return label;
    }

    /// <summary>The statement being assembled from an initial line and its continuation lines.</summary>
    private sealed class Builder(int? label, int line, List<string> leadingComments)
    {
        private readonly StringBuilder _text = new();

        // True while the text so far ends inside a character constant.
        private bool _inCharacterConstant;

        // The mark that opened the constant the text is in, an apostrophe
        // or a quotation mark; the other one inside it is a character.
        private char _mark;

        public List<string> InteriorComments { get; } = [];

        public void Append(string line)
        {
            var significant = line.AsSpan(0, Math.Min(line.Length, FixedFormLine.LastSignificantColumn));
            if (significant.Length <= StatementFieldIndex)
            {
                return;
            }

            var field = significant[StatementFieldIndex..];

            // A doubled mark inside a constant closes it and opens it
            // again, which leaves the state where it was, so no special
            // case is needed. An exclamation mark outside a constant, and
            // not among the characters after a count and an H, begins a
            // comment that runs to the end of the line: not FORTRAN 77's,
            // and in every compiler since.
            for (var index = 0; index < field.Length; index++)
            {
                var character = field[index];
                if (_inCharacterConstant)
                {
                    _inCharacterConstant = character != _mark;
                }
                else if (character is Apostrophe or Quote)
                {
                    _inCharacterConstant = true;
                    _mark = character;
                }
                else if (character is 'H' or 'h' && CountBefore(field, index) is { } count)
                {
                    index += count;
                }
                else if (character == '!')
                {
                    InteriorComments.Add(field[index..].TrimEnd().ToString());
                    field = field[..index];
                    break;
                }
            }

            _text.Append(field);

            // A line is 72 columns wide however little of it was typed. When
            // a character constant runs on to the next line, the blanks up to
            // column 72 are part of the constant, as compilers treat them.
            if (_inCharacterConstant && significant.Length < FixedFormLine.LastSignificantColumn)
            {
                _text.Append(' ', FixedFormLine.LastSignificantColumn - significant.Length);
            }
        }

        // The count before an H at the given place, where the H follows
        // digits that follow a parenthesis, a comma or a slash: so many
        // characters after it are text, whatever they are.
        private static int? CountBefore(ReadOnlySpan<char> field, int index)
        {
            var start = index;
            while (start > 0 && (char.IsAsciiDigit(field[start - 1]) || field[start - 1] == ' '))
            {
                start--;
            }

            var digits = field[start..index].ToString().Replace(" ", string.Empty, StringComparison.Ordinal);
            var before = field[..start].TrimEnd();
            return digits.Length is > 0 and < 6 && !before.IsEmpty && before[^1] is '(' or ',' or '/'
                ? int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture)
                : null;
        }

        public FixedFormStatement Build()
        {
            var text = _text.ToString();
            text = _inCharacterConstant ? text.TrimStart() : text.Trim();
            return new FixedFormStatement(label, text, line, leadingComments, InteriorComments);
        }
    }
}
