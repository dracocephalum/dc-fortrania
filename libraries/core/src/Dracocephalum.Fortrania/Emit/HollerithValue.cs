using System.Buffers.Binary;
using System.Text;
using Dracocephalum.Fortrania.Analysis;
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
/// The bytes are read as the processors .NET runs on keep a number, the
/// least significant first. A real number made of such bytes is written
/// into the translation as a number, which gives the same bytes back
/// unless they are no number at all; characters of the seven-bit set
/// never are.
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

    /// <summary>Makes the constant of a type that has the characters as its bytes.</summary>
    /// <param name="characters">The characters of the Hollerith constant.</param>
    /// <param name="type">The type of what takes them: any but character.</param>
    /// <returns>The constant, or <see langword="null"/> where the bytes are no number of that type.</returns>
    public static Constant? TryConvert(string characters, DataType type)
    {
        Span<byte> bytes = stackalloc byte[16];
        bytes.Fill((byte)' ');
        var size = type.GetStorageSize();
        Encoding.Latin1.GetBytes(characters.AsSpan(0, Math.Min(characters.Length, size)), bytes);

        var first = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        var second = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        var wide = BinaryPrimitives.ReadInt64LittleEndian(bytes);
        Constant value = type switch
        {
            DataType.Integer or DataType.Logical => new Constant.Integer(first),
            DataType.Real => new Constant.Real(BitConverter.Int32BitsToSingle(first)),
            DataType.DoublePrecision => new Constant.DoublePrecision(BitConverter.Int64BitsToDouble(wide)),
            DataType.Complex => new Constant.Complex(BitConverter.Int32BitsToSingle(first), BitConverter.Int32BitsToSingle(second)),
            _ => new Constant.DoubleComplex(
                BitConverter.Int64BitsToDouble(wide),
                BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(bytes[8..]))),
        };

        return value switch
        {
            Constant.Real real when float.IsNaN(real.Value) => null,
            Constant.DoublePrecision number when double.IsNaN(number.Value) => null,
            Constant.Complex complex when float.IsNaN(complex.RealPart) || float.IsNaN(complex.ImaginaryPart) => null,
            Constant.DoubleComplex complex when double.IsNaN(complex.RealPart) || double.IsNaN(complex.ImaginaryPart) => null,
            _ => value,
        };
    }
}
