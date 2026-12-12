using System.Text;

namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Turns the physical lines of free-form source, as Fortran 90 has it, into
/// whole statements: the same statements the reader of fixed form gives,
/// so that nothing after a reader knows which form a file was in. It joins
/// the lines an ampersand continues, parts the statements a semicolon
/// separates, and keeps every comment with the statement it belongs to.
/// </summary>
/// <remarks>
/// <para>
/// A line may be of any length: in this form how long a line is changes
/// nothing of what it means. The reference compiler refuses one past 132
/// characters unless asked, which <c>VARIANCES.md</c> lists.
/// </para>
/// <para>
/// The statements are read by the lexer of fixed form, to which a blank
/// outside a character constant is nothing. So a blank does not yet end a
/// name or a keyword here as the form has it, and a statement that only
/// its blanks tell from another is read as fixed form would read it.
/// </para>
/// </remarks>
internal static class FreeFormReader
{
    private const char Apostrophe = '\'';
    private const char Quote = '"';
    private const char Ampersand = '&';

    /// <summary>Reads every line from <paramref name="reader"/> and groups the lines into statements.</summary>
    /// <param name="reader">The source text.</param>
    /// <returns>The statements and comments of the source.</returns>
    /// <exception cref="FortranSyntaxException">The source breaks a rule of the free source form.</exception>
    public static SourceStatements Read(TextReader reader) => Read(reader, new Dictionary<string, long>());

    /// <summary>Reads every line from <paramref name="reader"/> that the conditions of the C preprocessor keep, and groups the lines into statements.</summary>
    /// <param name="reader">The source text.</param>
    /// <param name="definitions">The names those conditions are asked about, each with the number it is defined as.</param>
    /// <returns>The statements and comments of the source.</returns>
    /// <exception cref="FortranSyntaxException">The source breaks a rule of the free source form, or a condition of the preprocessor is malformed.</exception>
    public static SourceStatements Read(TextReader reader, IReadOnlyDictionary<string, long> definitions)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var statements = new List<SourceStatement>();
        var pendingComments = new List<string>();
        var interiorComments = new List<string>();
        var text = new StringBuilder();
        var firstLine = 0;
        var lineNumber = 0;

        // The mark of the character constant the text is in, where a line
        // ended inside one and goes on, and whether the line before ended
        // with an ampersand.
        var mark = '\0';
        var isContinued = false;

        var lines = SourceLines.Split(reader.ReadToEnd());
        var kept = PreprocessorConditions.Select(lines.Lines, definitions);
        foreach (var line in lines.Lines)
        {
            lineNumber++;
            if (!kept[lineNumber - 1])
            {
                continue;
            }

            var index = 0;
            while (index < line.Length && line[index] is ' ' or '\t')
            {
                index++;
            }

            // A line with nothing on it, or only a comment, belongs to
            // the statement that follows it, or sits inside the one that
            // is being continued.
            if (index == line.Length || (line[index] == '!' && mark == '\0'))
            {
                (isContinued ? interiorComments : pendingComments).Add(line[index..].TrimEnd());
                continue;
            }

            if (isContinued)
            {
                // An ampersand that begins the line says where the
                // statement goes on, to the character: what a constant or
                // a name cut in two needs. Without one it goes on from
                // the line's first character.
                if (line[index] == Ampersand)
                {
                    index++;
                }
                else if (mark != '\0')
                {
                    throw new FortranSyntaxException(lineNumber, "A character constant that goes on from the line before begins with an ampersand on this line.");
                }
            }
            else
            {
                firstLine = lineNumber;
            }

            isContinued = false;
            for (; index < line.Length; index++)
            {
                var character = line[index];
                if (mark != '\0')
                {
                    // An ampersand that is the last thing on the line
                    // inside a constant continues the constant, and is no
                    // character of it.
                    if (character == Ampersand && line.AsSpan(index + 1).Trim().IsEmpty)
                    {
                        isContinued = true;
                        break;
                    }

                    // A doubled mark closes the constant and opens it
                    // again, which leaves the state where it was.
                    text.Append(character);
                    mark = character == mark ? '\0' : mark;
                }
                else if (character is Apostrophe or Quote)
                {
                    mark = character;
                    text.Append(character);
                }
                else if (character == '!')
                {
                    interiorComments.Add(line[index..].TrimEnd());
                    break;
                }
                else if (character == Ampersand)
                {
                    // Outside a constant an ampersand ends what the line
                    // has of the statement; only a comment may follow.
                    var rest = line.AsSpan(index + 1).TrimStart();
                    if (!rest.IsEmpty && rest[0] != '!')
                    {
                        throw new FortranSyntaxException(lineNumber, "An ampersand is the last of its line, but for a comment.");
                    }

                    if (!rest.IsEmpty)
                    {
                        interiorComments.Add(rest.TrimEnd().ToString());
                    }

                    isContinued = true;
                    break;
                }
                else if (character == ';')
                {
                    Finish();
                    firstLine = lineNumber;
                }
                else
                {
                    text.Append(character);
                }
            }

            if (!isContinued)
            {
                if (mark != '\0')
                {
                    throw new FortranSyntaxException(lineNumber, "A character constant is not closed on its line, and the line does not end with an ampersand.");
                }

                Finish();
            }
        }

        if (isContinued)
        {
            throw new FortranSyntaxException(lineNumber, "The last line ends with an ampersand, and no line follows to go on with.");
        }

        return new SourceStatements(statements, pendingComments)
        {
            StrayCarriageReturns = lines.StrayCarriageReturns,
            FirstStrayLine = lines.FirstStrayLine,
        };

        // Ends the statement gathered so far, where there is one: a
        // semicolon with nothing before it ends nothing.
        void Finish()
        {
            var statement = text.ToString().AsSpan().Trim();
            text.Clear();
            if (statement.IsEmpty)
            {
                return;
            }

            // A label is digits at the start of a statement with a blank
            // after them.
            int? label = null;
            var digits = 0;
            while (digits < statement.Length && char.IsAsciiDigit(statement[digits]))
            {
                digits++;
            }

            if (digits > 0 && digits < statement.Length && statement[digits] is ' ' or '\t')
            {
                if (digits > 5)
                {
                    throw new FortranSyntaxException(firstLine, "A label has at most five digits.");
                }

                label = int.Parse(statement[..digits], System.Globalization.CultureInfo.InvariantCulture);
                statement = statement[digits..].TrimStart();
            }

            statements.Add(new SourceStatement(label, statement.ToString(), firstLine, pendingComments, interiorComments));
            pendingComments = [];
            interiorComments = [];
        }
    }
}
