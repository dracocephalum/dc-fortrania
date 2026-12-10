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

    // The last column a card had: what stands past column 72 and up to
    // here was its number in the deck.
    private const int LastCardColumn = 80;

    private static readonly System.Buffers.SearchValues<char> CardNumberCharacters =
        System.Buffers.SearchValues.Create(" 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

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
        var cutLines = 0;
        var firstCutLine = 0;

        // The whole file is read before its first line is cut, since how
        // its lines end is told from all of it.
        var lines = SourceLines.Split(reader.ReadToEnd());
        foreach (var line in lines.Lines)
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
                    NoteCut(current.Append(line));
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
                    NoteCut(current.Append(line));
                    break;
            }
        }

        if (current is not null)
        {
            statements.Add(current.Build());
        }

        return new FixedFormSource(statements, pendingComments)
        {
            CutLines = cutLines,
            FirstCutLine = firstCutLine,
            StrayCarriageReturns = lines.StrayCarriageReturns,
            FirstStrayLine = lines.FirstStrayLine,
        };

        void NoteCut(bool isCut)
        {
            if (isCut && cutLines++ == 0)
            {
                firstCutLine = lineNumber;
            }
        }
    }

    // Whether what a line has past column 72 looks like a part of its
    // statement and not like the number of a card. The number of a card
    // ends by column 80, is letters, digits and blanks, and ends with a
    // digit; it begins at column 73 with no blank before it, so a blank
    // there tells nothing. What stands there is not read either way.
    private static bool IsCut(string line)
    {
        if (line.Length <= FixedFormLine.LastSignificantColumn)
        {
            return false;
        }

        var past = line.AsSpan(FixedFormLine.LastSignificantColumn).TrimEnd();
        if (past.IsEmpty)
        {
            return false;
        }

        return past.Length > LastCardColumn - FixedFormLine.LastSignificantColumn
            || !char.IsAsciiDigit(past[^1])
            || past.ContainsAnyExcept(CardNumberCharacters);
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

        // How many characters of a Hollerith constant the lines so far
        // have left for the next line to give.
        private int _hollerithLeft;

        // The last character that is no blank of the lines so far, which
        // a count at the start of the next line follows.
        private char _lastSignificant = ' ';

        // Whether the statement begins as a DATA statement does, where a
        // count and an H may follow an asterisk.
        private bool _isData;

        public List<string> InteriorComments { get; } = [];

        // Adds a line to the statement, and tells whether what the line
        // has past column 72 looks cut off from it. A line that ends in
        // a comment does not: what is cut is the comment's.
        public bool Append(string line)
        {
            var significant = line.AsSpan(0, Math.Min(line.Length, FixedFormLine.LastSignificantColumn));
            if (significant.Length <= StatementFieldIndex)
            {
                return false;
            }

            var endsInComment = false;

            var field = significant[StatementFieldIndex..];
            if (_text.Length == 0)
            {
                _isData = HollerithConstant.IsData(field);
            }

            // A doubled mark inside a constant closes it and opens it
            // again, which leaves the state where it was, so no special
            // case is needed. An exclamation mark outside a constant, and
            // not among the characters after a count and an H, begins a
            // comment that runs to the end of the line: not FORTRAN 77's,
            // and in every compiler since.
            for (var index = 0; index < field.Length; index++)
            {
                var character = field[index];
                if (_hollerithLeft > 0)
                {
                    _hollerithLeft--;
                }
                else if (_inCharacterConstant)
                {
                    _inCharacterConstant = character != _mark;
                }
                else if (character is Apostrophe or Quote)
                {
                    _inCharacterConstant = true;
                    _mark = character;
                }
                else if (character is 'H' or 'h' && HollerithConstant.TryReadCount(field, index, _lastSignificant, _isData) is { } count)
                {
                    // The characters of the constant are passed over, and
                    // so are those of it that the next line has.
                    _hollerithLeft = Math.Max(0, index + count - (field.Length - 1));
                    index += count;
                }
                else if (character == '!')
                {
                    InteriorComments.Add(field[index..].TrimEnd().ToString());
                    field = field[..index];
                    endsInComment = true;
                    break;
                }
            }

            _text.Append(field);
            if (field.TrimEnd() is [.., var last])
            {
                _lastSignificant = last;
            }

            // A line is 72 columns wide however little of it was typed. When
            // a character constant runs on to the next line, the blanks up to
            // column 72 are part of the constant, as compilers treat them,
            // and the same of the characters after a count and an H.
            if (_hollerithLeft > 0 && significant.Length < FixedFormLine.LastSignificantColumn)
            {
                var blanks = Math.Min(_hollerithLeft, FixedFormLine.LastSignificantColumn - significant.Length);
                _text.Append(' ', blanks);
                _hollerithLeft -= blanks;
            }
            else if (_inCharacterConstant && significant.Length < FixedFormLine.LastSignificantColumn)
            {
                _text.Append(' ', FixedFormLine.LastSignificantColumn - significant.Length);
            }

            return !endsInComment && IsCut(line);
        }

        public FixedFormStatement Build()
        {
            var text = _text.ToString();
            text = _inCharacterConstant ? text.TrimStart() : text.Trim();
            return new FixedFormStatement(label, text, line, leadingComments, InteriorComments);
        }
    }
}
