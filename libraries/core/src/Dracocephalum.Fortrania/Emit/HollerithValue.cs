using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// What a Hollerith constant is where a number is wanted: its characters
/// as they lie in memory, from the left, with blanks after them up to the
/// size of what takes them, and no more of them than that size. It is
/// what the standard before FORTRAN 77 had for text, kept in numbers, and
/// what the reference compiler still does.
/// </summary>
/// <remarks>
/// The translation is given the characters and not the number they are:
/// which number that is depends on the order a machine keeps the bytes of
/// a number in, and one translation runs on machines of either order. The
/// runtime reads the number from the characters where it runs.
/// </remarks>
internal static class HollerithValue
{
    // The size of the largest number that is not two numbers.
    private const int LargestNumberSize = 8;

    /// <summary>Gets the characters of a Hollerith constant from the constant as the lexer wrote it.</summary>
    /// <param name="literal">The constant: a character constant between apostrophes.</param>
    /// <returns>Its characters.</returns>
    public static string GetCharacters(Expression.Literal literal) =>
        literal.Text[1..^1].Replace("''", "'", StringComparison.Ordinal);

    /// <summary>
    /// Adds blanks to characters up to a whole number of the largest
    /// numbers, for a procedure that takes them as numbers and so reads
    /// whole numbers of them.
    /// </summary>
    /// <param name="characters">The characters of a Hollerith constant.</param>
    /// <returns>The characters, and the blanks after them.</returns>
    public static string PadToWholeNumbers(string characters) =>
        characters.PadRight((characters.Length + LargestNumberSize - 1) / LargestNumberSize * LargestNumberSize);

    /// <summary>Fits characters to what takes them: as many as it has bytes, blanks after them where they are fewer.</summary>
    /// <param name="characters">The characters of a Hollerith constant.</param>
    /// <param name="type">The type of what takes them: any but character.</param>
    /// <returns>The characters that become its bytes.</returns>
    public static string FitTo(string characters, DataType type)
    {
        var size = type.GetStorageSize();
        return characters.Length >= size ? characters[..size] : characters.PadRight(size);
    }
}
