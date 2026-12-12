using System.Globalization;

namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Tells which lines of a source file the conditions of the C
/// preprocessor keep: <c>#if</c>, <c>#ifdef</c>, <c>#ifndef</c>,
/// <c>#elif</c>, <c>#else</c> and <c>#endif</c>, by the names a
/// translation's settings define. It is the part of that preprocessor
/// libraries use to hold several builds in one file, and the only part
/// read: a name is not replaced in the lines kept, and nothing is
/// defined or included by a line of the file.
/// </summary>
/// <remarks>
/// A condition is of whole numbers: a name is the number it is defined
/// as and nothing where it is not defined, <c>defined ( NAME )</c> is
/// one or nothing, and the operators are those of the preprocessor for
/// comparing and for joining conditions.
/// </remarks>
internal static class PreprocessorConditions
{
    /// <summary>Tells, for each line of a file, whether it is kept: a line of the preprocessor itself never is.</summary>
    /// <param name="lines">The lines of the file.</param>
    /// <param name="definitions">The names defined, each with the number it is.</param>
    /// <exception cref="FortranSyntaxException">A condition is malformed, an <c>#if</c> is not closed, or a line asks of the preprocessor what is not read.</exception>
    public static bool[] Select(IReadOnlyList<string> lines, IReadOnlyDictionary<string, long> definitions)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(definitions);

        var kept = new bool[lines.Count];
        var open = new Stack<Block>();
        for (var index = 0; index < lines.Count; index++)
        {
            var isKept = open.Count == 0 || open.Peek().IsTaking;
            var line = lines[index].AsSpan().TrimStart();
            if (line.IsEmpty || line[0] != '#')
            {
                kept[index] = isKept;
                continue;
            }

            var number = index + 1;
            var directive = line[1..].TrimStart();
            var length = 0;
            while (length < directive.Length && char.IsAsciiLetter(directive[length]))
            {
                length++;
            }

            var rest = directive[length..].ToString();
            switch (directive[..length])
            {
                case "if":
                    open.Push(new Block(number, isKept, isKept && Evaluate(rest, definitions, number) != 0));
                    break;
                case "ifdef":
                    open.Push(new Block(number, isKept, isKept && definitions.ContainsKey(ReadName(rest, number))));
                    break;
                case "ifndef":
                    open.Push(new Block(number, isKept, isKept && !definitions.ContainsKey(ReadName(rest, number))));
                    break;
                case "elif":
                    var chosen = Innermost(open, "#elif", number);
                    if (chosen.HasElse)
                    {
                        throw new FortranSyntaxException(number, $"#elif follows the #else of the #if on line {chosen.Line}.");
                    }

                    chosen.Take(chosen.IsOuterTaking && !chosen.WasTaken && Evaluate(rest, definitions, number) != 0);
                    break;
                case "else":
                    var other = Innermost(open, "#else", number);
                    if (other.HasElse)
                    {
                        throw new FortranSyntaxException(number, $"The #if on line {other.Line} has #else twice.");
                    }

                    other.HasElse = true;
                    other.Take(other.IsOuterTaking && !other.WasTaken);
                    break;
                case "endif":
                    Innermost(open, "#endif", number);
                    open.Pop();
                    break;
                default:
                    // What is not kept may ask anything: it is not read.
                    if (isKept)
                    {
                        throw new FortranSyntaxException(
                            number,
                            $"The line asks the C preprocessor for '#{directive[..length]}', which is not handled: only its conditions are, #if to #endif.");
                    }

                    break;
            }
        }

        return open.TryPeek(out var unclosed)
            ? throw new FortranSyntaxException(unclosed.Line, "The #if on this line has no #endif.")
            : kept;
    }

    private static Block Innermost(Stack<Block> open, string directive, int line) =>
        open.TryPeek(out var block) ? block : throw new FortranSyntaxException(line, $"{directive} has no #if to belong to.");

    private static string ReadName(string text, int line)
    {
        var name = text.Trim();
        return name.Length > 0 && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_') && !char.IsAsciiDigit(name[0])
            ? name
            : throw new FortranSyntaxException(line, "A name is expected after #ifdef or #ifndef, and nothing else.");
    }

    private static long Evaluate(string condition, IReadOnlyDictionary<string, long> definitions, int line)
    {
        var parser = new Parser(condition, definitions, line);
        var value = parser.ParseOr();
        parser.ExpectEnd();
        return value;
    }

    // One #if to its #endif: whether what stands around it is kept,
    // whether the part being read is, and whether a part before it was.
    private sealed class Block(int line, bool isOuterTaking, bool isTaking)
    {
        public int Line { get; } = line;

        public bool IsOuterTaking { get; } = isOuterTaking;

        public bool IsTaking { get; private set; } = isTaking;

        public bool WasTaken { get; private set; } = isTaking;

        public bool HasElse { get; set; }

        public void Take(bool isTaken)
        {
            IsTaking = isTaken;
            WasTaken |= isTaken;
        }
    }

    // A condition read from left to right, each operator after those that
    // bind tighter, as the preprocessor has them.
    private sealed class Parser(string text, IReadOnlyDictionary<string, long> definitions, int line)
    {
        private int _position;

        public long ParseOr()
        {
            var value = ParseAnd();
            while (TryRead("||"))
            {
                var right = ParseAnd();
                value = value != 0 || right != 0 ? 1 : 0;
            }

            return value;
        }

        public void ExpectEnd()
        {
            SkipBlanks();
            if (_position < text.Length)
            {
                throw Fail($"'{text[_position..].Trim()}' is not expected in a condition.");
            }
        }

        private long ParseAnd()
        {
            var value = ParseComparison();
            while (TryRead("&&"))
            {
                var right = ParseComparison();
                value = value != 0 && right != 0 ? 1 : 0;
            }

            return value;
        }

        private long ParseComparison()
        {
            var left = ParseUnary();
            foreach (var op in (string[])["==", "!=", ">=", "<=", ">", "<"])
            {
                if (!TryRead(op))
                {
                    continue;
                }

                var right = ParseUnary();
                var holds = op switch
                {
                    "==" => left == right,
                    "!=" => left != right,
                    ">=" => left >= right,
                    "<=" => left <= right,
                    ">" => left > right,
                    _ => left < right,
                };
                return holds ? 1 : 0;
            }

            return left;
        }

        private long ParseUnary()
        {
            SkipBlanks();

            // An exclamation mark before an equals sign is the operator
            // of two characters, and none stands before a value.
            if (_position < text.Length && text[_position] == '!' && !(_position + 1 < text.Length && text[_position + 1] == '='))
            {
                _position++;
                return ParseUnary() == 0 ? 1 : 0;
            }

            if (TryRead("("))
            {
                var inner = ParseOr();
                Expect(")");
                return inner;
            }

            var start = _position;
            while (_position < text.Length && (char.IsAsciiLetterOrDigit(text[_position]) || text[_position] == '_'))
            {
                _position++;
            }

            var word = text[start.._position];
            if (word.Length == 0)
            {
                throw Fail("A name, a number or a parenthesis is expected in a condition.");
            }

            if (char.IsAsciiDigit(word[0]))
            {
                return long.TryParse(word, CultureInfo.InvariantCulture, out var number) ? number : throw Fail($"'{word}' is no whole number.");
            }

            if (word != "defined")
            {
                return definitions.GetValueOrDefault(word);
            }

            // defined NAME and defined ( NAME ) are the same.
            var isInParentheses = TryRead("(");
            SkipBlanks();
            start = _position;
            while (_position < text.Length && (char.IsAsciiLetterOrDigit(text[_position]) || text[_position] == '_'))
            {
                _position++;
            }

            if (_position == start)
            {
                throw Fail("A name is expected after 'defined'.");
            }

            var name = text[start.._position];
            if (isInParentheses)
            {
                Expect(")");
            }

            return definitions.ContainsKey(name) ? 1 : 0;
        }

        private bool TryRead(string symbol)
        {
            SkipBlanks();
            if (string.CompareOrdinal(text, _position, symbol, 0, symbol.Length) != 0)
            {
                return false;
            }

            _position += symbol.Length;
            return true;
        }

        private void Expect(string symbol)
        {
            if (!TryRead(symbol))
            {
                throw Fail($"'{symbol}' is expected in a condition.");
            }
        }

        private void SkipBlanks()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position]))
            {
                _position++;
            }
        }

        private FortranSyntaxException Fail(string message) => new(line, message);
    }
}
