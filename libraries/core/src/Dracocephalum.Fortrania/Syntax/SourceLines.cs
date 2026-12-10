namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// The lines of a source file, cut where the file itself ends its lines.
/// A line feed ends a line, with a carriage return before it or without.
/// A carriage return on its own is what ended a line on systems of long
/// ago, and is also what an editor or a conversion leaves in the middle
/// of a line by accident; which it is in a file is told from the file.
/// </summary>
/// <remarks>
/// <para>
/// Where a file has as many carriage returns on their own as it has line
/// feeds, or more, they are its line ends, and each ends a line as a line
/// feed does. Where it has fewer, they are strays in a file whose lines
/// end otherwise, and each is taken out as though it were not there: it
/// ends nothing and fills no column, which is what the reference compiler
/// does with one. A file that mixes the two, a part from a system of long
/// ago set into one that is not, is read wrongly by the second rule, and
/// so the strays are counted for whoever reads the file to say.
/// </para>
/// </remarks>
/// <param name="Lines">The lines, in order, without what ended them.</param>
/// <param name="StrayCarriageReturns">How many carriage returns on their own were taken out of lines.</param>
/// <param name="FirstStrayLine">The line the first of them was taken out of, from one, or zero where there is none.</param>
internal sealed record SourceLines(IReadOnlyList<string> Lines, int StrayCarriageReturns, int FirstStrayLine)
{
    private const char CarriageReturn = (char)13;
    private const char LineFeed = (char)10;

    /// <summary>Cuts a file's text into its lines.</summary>
    /// <param name="text">The whole text of the file.</param>
    /// <returns>The lines, and the carriage returns taken out of them.</returns>
    public static SourceLines Split(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var alone = 0;
        var lineFeeds = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == LineFeed)
            {
                lineFeeds++;
            }
            else if (text[index] == CarriageReturn && (index + 1 == text.Length || text[index + 1] != LineFeed))
            {
                alone++;
            }
        }

        var endsLines = alone >= lineFeeds;
        var lines = new List<string>();
        var strays = 0;
        var firstStray = 0;
        var start = 0;
        var hasStray = false;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character != LineFeed && character != CarriageReturn)
            {
                continue;
            }

            var isPair = character == CarriageReturn && index + 1 < text.Length && text[index + 1] == LineFeed;
            if (character == CarriageReturn && !isPair && !endsLines)
            {
                strays++;
                hasStray = true;
                if (firstStray == 0)
                {
                    firstStray = lines.Count + 1;
                }

                continue;
            }

            lines.Add(Take(text, start, index, hasStray));
            hasStray = false;
            index += isPair ? 1 : 0;
            start = index + 1;
        }

        // What follows the last line end is a line, unless nothing does.
        if (start < text.Length)
        {
            lines.Add(Take(text, start, text.Length, hasStray));
        }

        return new SourceLines(lines, strays, firstStray);
    }

    private static string Take(string text, int start, int end, bool hasStray)
    {
        var line = text[start..end];
        return hasStray ? line.Replace(CarriageReturn.ToString(), string.Empty, StringComparison.Ordinal) : line;
    }
}
