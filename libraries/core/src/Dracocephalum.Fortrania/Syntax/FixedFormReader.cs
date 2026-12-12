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

    private const char Apostrophe = '\'';
    private const char Quote = '"';

    /// <summary>Reads every line from <paramref name="reader"/> and groups the lines into statements.</summary>
    /// <param name="reader">The source text.</param>
    /// <returns>The statements and comments of the source.</returns>
    /// <exception cref="FortranFixedFormSyntaxException">The source breaks a rule of the fixed source form.</exception>
    public static SourceStatements Read(TextReader reader) => Read(reader, new Dictionary<string, long>());

    /// <summary>Reads every line from <paramref name="reader"/> that the conditions of the C preprocessor keep, and groups the lines into statements.</summary>
    /// <param name="reader">The source text.</param>
    /// <param name="definitions">The names those conditions are asked about, each with the number it is defined as.</param>
    /// <returns>The statements and comments of the source.</returns>
    /// <exception cref="FortranFixedFormSyntaxException">The source breaks a rule of the fixed source form.</exception>
    /// <exception cref="FortranSyntaxException">A condition of the preprocessor is malformed.</exception>
    public static SourceStatements Read(TextReader reader, IReadOnlyDictionary<string, long> definitions)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var statements = new List<SourceStatement>();
        var pendingComments = new List<string>();
        Builder? current = null;
        var lineNumber = 0;
        var statementLines = 0;
        var numbered = 0;
        var firstNumbered = 0;
        var pastLastColumn = 0;
        var firstPastLastColumn = 0;

        // The whole file is read before its first line is cut, since how
        // its lines end is told from all of it.
        var lines = SourceLines.Split(reader.ReadToEnd());
        var kept = PreprocessorConditions.Select(lines.Lines, definitions);
        foreach (var line in lines.Lines)
        {
            lineNumber++;
            if (!kept[lineNumber - 1])
            {
                continue;
            }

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

        // Where most lines of statements have something in the columns
        // of a card's number, the file is a deck of cards, whatever
        // stands there: a number, a name alone, the mark of a revision.
        // Where no more than half have, nothing tells the number of a
        // card from the end of a statement typed too long, and each
        // such line is counted. Past the last column of a card nothing
        // is a number, in either.
        var isDeck = numbered * 2 > statementLines;
        var cutLines = pastLastColumn + (isDeck ? 0 : numbered);
        var firstCutLine = isDeck || firstNumbered == 0
            ? firstPastLastColumn
            : firstPastLastColumn == 0 ? firstNumbered : Math.Min(firstNumbered, firstPastLastColumn);

        return new SourceStatements(statements, pendingComments)
        {
            CutLines = cutLines,
            FirstCutLine = firstCutLine,
            StrayCarriageReturns = lines.StrayCarriageReturns,
            FirstStrayLine = lines.FirstStrayLine,
        };

        void NoteCut(PastColumn72 past)
        {
            statementLines++;
            switch (past)
            {
                case PastColumn72.InCardColumns:
                    if (numbered++ == 0)
                    {
                        firstNumbered = lineNumber;
                    }

                    break;
                case PastColumn72.PastLastColumn:
                    if (pastLastColumn++ == 0)
                    {
                        firstPastLastColumn = lineNumber;
                    }

                    break;
            }
        }
    }

    // What a line has past column 72, where nothing is read. The number
    // of a card ends by column 80; it begins at column 73 with no blank
    // before it, so a blank there tells nothing.
    private static PastColumn72 Classify(string line)
    {
        if (line.Length <= FixedFormLine.LastSignificantColumn)
        {
            return PastColumn72.Nothing;
        }

        var past = line.AsSpan(FixedFormLine.LastSignificantColumn).TrimEnd();
        if (past.IsEmpty)
        {
            return PastColumn72.Nothing;
        }

        return past.Length > LastCardColumn - FixedFormLine.LastSignificantColumn
            ? PastColumn72.PastLastColumn
            : PastColumn72.InCardColumns;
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

    /// <summary>What a line of a statement has past column 72.</summary>
    private enum PastColumn72
    {
        /// <summary>Nothing, or the end of a comment.</summary>
        Nothing,

        /// <summary>Something that ends by column 80, where the number of a card stood.</summary>
        InCardColumns,

        /// <summary>Something that goes past column 80.</summary>
        PastLastColumn,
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

        // Adds a line to the statement, and tells what the line has past
        // column 72. A line that ends in a comment has nothing there
        // that matters: what is cut is the comment's.
        public PastColumn72 Append(string line)
        {
            var significant = line.AsSpan(0, Math.Min(line.Length, FixedFormLine.LastSignificantColumn));
            if (significant.Length <= StatementFieldIndex)
            {
                return PastColumn72.Nothing;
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

            return endsInComment ? PastColumn72.Nothing : Classify(line);
        }

        public SourceStatement Build()
        {
            var text = _text.ToString();
            text = _inCharacterConstant ? text.TrimStart() : text.Trim();
            return new SourceStatement(label, text, line, leadingComments, InteriorComments);
        }
    }
}
