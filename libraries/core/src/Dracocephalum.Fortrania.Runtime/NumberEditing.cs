// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Buffers;
using System.Globalization;
using System.Text;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Turns numbers into the characters a format asks for, and back. A field
/// too narrow for its number is filled with asterisks, as the language has
/// it. Rounding is of the number's exact value, and a value exactly half
/// way goes to the even digit, as in the reference compiler's library.
/// </summary>
internal static class NumberEditing
{
    // More digits than any number of 64 bits has after its first, so that
    // asking for this many gives the exact value.
    private const int ExactDigits = 770;

    // The largest exponent a field read as a number may have, either way.
    private const int LargestExponent = 9999;

    private const byte Blank = (byte)' ';

    private static readonly SearchValues<char> MantissaCharacters = SearchValues.Create("+-.0123456789");

    /// <summary><c>Iw</c> or <c>Iw.m</c>.</summary>
    /// <param name="value">The number.</param>
    /// <param name="width">The field's width.</param>
    /// <param name="least">The fewest digits to write, or -1 for no such limit. With zero, a zero is written as blanks.</param>
    /// <param name="showsPlus">Whether a number that is not negative is written with a plus sign, as <c>SP</c> asks.</param>
    /// <returns>The field, <paramref name="width"/> characters long.</returns>
    public static string Integer(long value, int width, int least, bool showsPlus = false)
    {
        var digits = Math.Abs((decimal)value).ToString(CultureInfo.InvariantCulture);
        if (least == 0 && value == 0)
        {
            digits = string.Empty;
        }
        else if (least > digits.Length)
        {
            digits = digits.PadLeft(least, '0');
        }

        // A zero written with no digit is blanks, and has no sign either.
        return Field(digits.Length == 0 ? digits : (value < 0 ? "-" : showsPlus ? "+" : string.Empty) + digits, width);
    }

    /// <summary><c>Lw</c>.</summary>
    /// <param name="value">The value.</param>
    /// <param name="width">The field's width.</param>
    /// <returns>The field: <c>T</c> or <c>F</c> at its right end.</returns>
    public static string Logical(bool value, int width) => Field(value ? "T" : "F", width);

    /// <summary><c>Fw.d</c>.</summary>
    /// <param name="value">The number.</param>
    /// <param name="width">The field's width.</param>
    /// <param name="decimals">The digits after the point.</param>
    /// <param name="scale">The scale factor in effect: the number is written multiplied by ten to that power.</param>
    /// <param name="showsPlus">Whether a number that is not negative is written with a plus sign, as <c>SP</c> asks.</param>
    /// <returns>The field, <paramref name="width"/> characters long.</returns>
    public static string Fixed(double value, int width, int decimals, int scale = 0, bool showsPlus = false)
    {
        if (!double.IsFinite(value))
        {
            return NotFinite(value, width, showsPlus);
        }

        var sign = GetSign(value, showsPlus);

        // The scale factor moves the point and no digit: so many more of
        // the number's own digits are kept, and none is worked out twice.
        var (digits, exponent) = Round(Math.Abs(value), significant: null, decimals + scale);
        if (digits.Length > 0)
        {
            exponent += scale;
        }

        // The digits stand for 0.d1d2... times ten to the exponent; the
        // point goes after the first so many of them.
        var whole = exponent > 0 ? digits[..Math.Min(exponent, digits.Length)].PadRight(exponent, '0') : string.Empty;
        var fraction = exponent >= 0
            ? (exponent < digits.Length ? digits[exponent..] : string.Empty)
            : new string('0', -exponent) + digits;
        fraction = fraction.PadRight(decimals, '0')[..decimals];

        return Pointed(sign, whole, fraction, string.Empty, width);
    }

    /// <summary><c>Ew.d</c>, <c>Ew.dEe</c> or <c>Dw.d</c>.</summary>
    /// <param name="value">The number.</param>
    /// <param name="width">The field's width.</param>
    /// <param name="decimals">The digits after the point.</param>
    /// <param name="exponentDigits">The digits of the exponent, or -1 where the format gives none.</param>
    /// <param name="letter">The letter before the exponent.</param>
    /// <param name="scale">The scale factor in effect: how many digits stand before the point.</param>
    /// <param name="showsPlus">Whether a number that is not negative is written with a plus sign, as <c>SP</c> asks.</param>
    /// <returns>The field, <paramref name="width"/> characters long.</returns>
    public static string Exponent(double value, int width, int decimals, int exponentDigits, char letter, int scale, bool showsPlus = false)
    {
        if (!double.IsFinite(value))
        {
            return NotFinite(value, width, showsPlus);
        }

        // With no scale factor the digits follow the point. A positive one
        // puts so many digits before it and writes one digit more in all;
        // a negative one puts so many zeros after it in place of digits.
        var significant = scale > 0 ? decimals + 1 : decimals + scale;
        if (scale > decimals + 1 || significant < 1)
        {
            return new string('*', width);
        }

        var sign = GetSign(value, showsPlus);
        var digits = new string('0', significant);
        var exponent = 0;
        if (value != 0)
        {
            (digits, exponent) = Round(Math.Abs(value), significant, decimals: null);
            exponent -= scale;
        }

        var whole = scale > 0 ? digits[..scale] : string.Empty;
        var fraction = scale > 0 ? digits[scale..] : new string('0', -scale) + digits;

        return GetExponentText(exponent, exponentDigits, letter) is { } tail
            ? Pointed(sign, whole, fraction, tail, width)
            : new string('*', width);
    }

    /// <summary>
    /// <c>ENw.d</c> or <c>ENw.dEe</c> of Fortran 90: a number with an
    /// exponent that is a multiple of three, and so with one to three
    /// digits before the point, the first of them no zero unless the
    /// number is. The scale factor does not count for it.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="width">The field's width.</param>
    /// <param name="decimals">The digits after the point.</param>
    /// <param name="exponentDigits">The digits of the exponent, or -1 where the format gives none.</param>
    /// <param name="isSingle">Whether the number is of single precision, which where its first digit stands is then worked out in.</param>
    /// <param name="showsPlus">Whether a number that is not negative is written with a plus sign, as <c>SP</c> asks.</param>
    /// <returns>The field, <paramref name="width"/> characters long.</returns>
    public static string Engineering(double value, int width, int decimals, int exponentDigits, bool isSingle, bool showsPlus = false)
    {
        if (!double.IsFinite(value))
        {
            return NotFinite(value, width, showsPlus);
        }

        var whole = "0";
        var fraction = new string('0', decimals);
        var power = 0;
        if (value != 0)
        {
            // How many digits are worked out is settled before the
            // number is rounded to them, from where its first digit
            // stands, and that is found as the reference compiler's
            // library finds it: from the number rounded to one digit, and
            // for a one, which may have come from nines, by a product in
            // the number's own precision. The digits are then laid out by
            // where the first of them came to stand. For a number within
            // a bit of a power of ten the two can differ, and it is then
            // written with a digit less, or with its last digit cut off:
            // so it is there, and so it is here.
            var size = Math.Abs(value);
            var (leading, rounded) = Round(size, 1, decimals: null);
            var estimate = rounded - 1;
            if (leading[0] == '1' && (isSingle ? IsBelowPower((float)size, estimate) : IsBelowPower(size, estimate)))
            {
                estimate--;
            }

            var (digits, exponent) = Round(size, decimals + 1 + (((estimate % 3) + 3) % 3), decimals: null);
            var first = exponent - 1;
            var before = (((first % 3) + 3) % 3) + 1;
            power = first - before + 1;
            digits = digits.PadRight(before + decimals, '0');
            whole = digits[..before];
            fraction = digits.Substring(before, decimals);
        }

        return GetExponentText(power, exponentDigits, 'E') is { } tail
            ? Pointed(GetSign(value, showsPlus), whole, fraction, tail, width)
            : new string('*', width);
    }

    /// <summary>
    /// <c>Gw.d</c> or <c>Gw.dEe</c>: a number that rounds to less than a
    /// tenth, or to more than <paramref name="digits"/> digits before the
    /// point, is written as <c>E</c> writes it. Any other is written
    /// without an exponent, with as many digits in all, and with blanks
    /// where the exponent would stand; the scale factor does not count
    /// for it.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="width">The field's width.</param>
    /// <param name="digits">The significant digits; more than none.</param>
    /// <param name="exponentDigits">The digits of the exponent, or -1 where the format gives none.</param>
    /// <param name="scale">The scale factor in effect.</param>
    /// <param name="isSingle">Whether the number is of single precision, which the limits are then worked out in.</param>
    /// <param name="showsPlus">Whether a number that is not negative is written with a plus sign, as <c>SP</c> asks.</param>
    /// <returns>The field, <paramref name="width"/> characters long.</returns>
    public static string General(double value, int width, int digits, int exponentDigits, int scale, bool isSingle, bool showsPlus = false)
    {
        if (!double.IsFinite(value))
        {
            return NotFinite(value, width, showsPlus);
        }

        // Zero is written as a number below ten is.
        var size = Math.Abs(value);
        var places = value == 0 ? 1 : isSingle ? CountPlaces((float)size, digits) : CountPlaces(size, digits);
        if (places < 0)
        {
            return Exponent(value, width, digits, exponentDigits, 'E', scale, showsPlus);
        }

        // A field too narrow for the blanks keeps one place for the number.
        var blanks = Math.Min(exponentDigits > 0 ? exponentDigits + 2 : 4, width - 1);
        var plain = Fixed(value, width - blanks, digits - places, 0, showsPlus);
        return plain.StartsWith('*') ? new string('*', width) : plain + new string(' ', blanks);
    }

    /// <summary>
    /// A number as list-directed output has it: with all the digits its
    /// type holds, as a plain number where it is neither very large nor
    /// very small, followed by blanks where an exponent would stand, and
    /// with an exponent otherwise.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="width">The field's width.</param>
    /// <param name="digits">The significant digits to write.</param>
    /// <param name="exponentDigits">The digits of an exponent.</param>
    /// <returns>The field, <paramref name="width"/> characters long.</returns>
    public static string ListDirected(double value, int width, int digits, int exponentDigits)
    {
        if (!double.IsFinite(value))
        {
            return NotFinite(value, width);
        }

        var sign = double.IsNegative(value) ? "-" : string.Empty;
        var (all, exponent) = value == 0 ? (new string('0', digits), 1) : Round(Math.Abs(value), digits, decimals: null);

        if (exponent >= 0 && exponent <= digits)
        {
            var whole = exponent > 0 ? all[..exponent] : "0";
            var plain = sign + whole + "." + all[exponent..];
            return plain.PadLeft(width - exponentDigits - 2).PadRight(width);
        }

        var power = exponent - 1;
        var size = Math.Abs(power).ToString(CultureInfo.InvariantCulture).PadLeft(exponentDigits, '0');
        return (sign + all[..1] + "." + all[1..] + "E" + (power < 0 ? "-" : "+") + size).PadLeft(width);
    }

    /// <summary>
    /// A part of a complex value as list-directed output has it: as
    /// <see cref="ListDirected"/> writes the number, without the blanks around
    /// it, and with one digit more where it has an exponent, which is how
    /// the reference compiler writes a part and not a number by itself.
    /// </summary>
    /// <param name="value">The part.</param>
    /// <param name="width">The width of the field a number by itself is given.</param>
    /// <param name="digits">The significant digits a number by itself is written with.</param>
    /// <param name="exponentDigits">The digits of an exponent.</param>
    /// <returns>The part's text.</returns>
    public static string ListDirectedPart(double value, int width, int digits, int exponentDigits)
    {
        var alone = ListDirected(value, width, digits, exponentDigits).Trim();
        if (!double.IsFinite(value) || !alone.Contains('E', StringComparison.Ordinal))
        {
            return alone;
        }

        var (all, exponent) = Round(Math.Abs(value), digits + 1, decimals: null);
        var power = exponent - 1;
        var size = Math.Abs(power).ToString(CultureInfo.InvariantCulture).PadLeft(exponentDigits, '0');
        return (double.IsNegative(value) ? "-" : string.Empty) + all[..1] + "." + all[1..] + "E" + (power < 0 ? "-" : "+") + size;
    }

    /// <summary>Reads a field as an integer.</summary>
    /// <param name="field">The field's characters. A field of blanks is zero.</param>
    /// <param name="blanksAreZeros">Whether a blank after the field's first character that is none counts as a zero; otherwise blanks do not count.</param>
    /// <param name="value">The number.</param>
    /// <returns>Whether the field holds an integer that fits.</returns>
    public static bool TryInteger(ReadOnlySpan<byte> field, bool blanksAreZeros, out int value)
    {
        value = 0;
        var index = field.IndexOfAnyExcept(Blank);
        if (index < 0)
        {
            return true;
        }

        var isNegative = field[index] == '-';
        if (field[index] is (byte)'+' or (byte)'-')
        {
            index++;
        }

        // Kept below zero, where the most negative integer fits.
        long number = 0;
        var hasDigits = false;
        for (; index < field.Length; index++)
        {
            var character = field[index];
            if (character == Blank)
            {
                if (!blanksAreZeros)
                {
                    continue;
                }

                character = (byte)'0';
            }
            else if (character is < (byte)'0' or > (byte)'9')
            {
                return false;
            }

            hasDigits = true;
            number = (number * 10) - (character - '0');
            if (number < int.MinValue)
            {
                return false;
            }
        }

        if (!hasDigits || (!isNegative && number == int.MinValue))
        {
            return false;
        }

        value = (int)(isNegative ? number : -number);
        return true;
    }

    /// <summary>Reads a field as a number, for <c>F</c>, <c>E</c>, <c>D</c> or <c>G</c>, as the reference compiler's library reads one.</summary>
    /// <param name="field">The field's characters. A field of blanks is zero.</param>
    /// <param name="decimals">Where the field has no point: how many of its last digits follow one.</param>
    /// <param name="scale">The scale factor in effect, which a field without an exponent is divided by ten to the power of.</param>
    /// <param name="blanksAreZeros">Whether a blank after the field's first character that is none counts as a zero; otherwise blanks do not count.</param>
    /// <param name="value">The number.</param>
    /// <returns>Whether the field holds a number.</returns>
    public static bool TryReal(ReadOnlySpan<byte> field, int decimals, int scale, bool blanksAreZeros, out double value)
    {
        value = 0;
        var index = field.IndexOfAnyExcept(Blank);
        if (index < 0)
        {
            return true;
        }

        var isNegative = field[index] == '-';
        if (field[index] is (byte)'+' or (byte)'-')
        {
            // A sign with nothing after it is zero, and not a negative one.
            if (field[++index..].IndexOfAnyExcept(Blank) < 0)
            {
                return true;
            }
        }

        // The digits and the point, then E and an exponent of at most
        // five digits, which is what is given to the conversion.
        var text = field.Length <= 256 ? stackalloc char[field.Length + 8] : new char[field.Length + 8];
        var length = 0;
        var hasPoint = false;
        for (; index < field.Length; index++)
        {
            var character = field[index];
            if (character == Blank)
            {
                if (blanksAreZeros)
                {
                    text[length++] = '0';
                }
            }
            else if (character is >= (byte)'0' and <= (byte)'9')
            {
                text[length++] = (char)character;
            }
            else if (character == '.' && !hasPoint)
            {
                hasPoint = true;
                text[length++] = '.';
            }
            else
            {
                break;
            }
        }

        // The exponent comes after a letter, or after a sign alone.
        // Blanks between the letter and what follows never count.
        long exponent = -scale;
        if (index < field.Length)
        {
            var letter = field[index] | 0x20;
            if (letter is 'e' or 'd' or 'q')
            {
                index++;
                var next = field[index..].IndexOfAnyExcept(Blank);
                index = next < 0 ? field.Length : index + next;
            }
            else if (field[index] is not ((byte)'+' or (byte)'-'))
            {
                return false;
            }

            var isSmall = index < field.Length && field[index] == '-';
            if (index < field.Length && field[index] is (byte)'+' or (byte)'-')
            {
                index++;
            }

            exponent = 0;
            var hasDigits = false;
            for (; index < field.Length; index++)
            {
                var character = field[index];
                if (character == Blank)
                {
                    if (!blanksAreZeros)
                    {
                        continue;
                    }

                    character = (byte)'0';
                }
                else if (character is < (byte)'0' or > (byte)'9')
                {
                    return false;
                }

                hasDigits = true;
                exponent = Math.Min((exponent * 10) + (character - '0'), LargestExponent + 1L + int.MaxValue);
            }

            if (!hasDigits)
            {
                return false;
            }

            exponent = isSmall ? -exponent : exponent;
        }

        if (!hasPoint)
        {
            exponent -= decimals;
        }

        // The reference compiler's library takes no exponent of more than
        // four digits, counted once the point is where the format has it.
        if (Math.Abs(exponent) > LargestExponent)
        {
            return false;
        }

        if (text[..length].IndexOfAnyExcept('.') >= 0)
        {
            text[length++] = 'E';
            exponent.TryFormat(text[length..], out var written, default, CultureInfo.InvariantCulture);
            if (!double.TryParse(text[..(length + written)], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return false;
            }
        }

        if (isNegative)
        {
            value = -value;
        }

        return true;
    }

    /// <summary>Reads a field as a logical value: its first letter decides, after blanks and an optional point.</summary>
    /// <param name="field">The field's characters.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether the field begins with <c>T</c> or <c>F</c>.</returns>
    public static bool TryLogical(ReadOnlySpan<byte> field, out bool value)
    {
        var text = Compact(field).ToUpperInvariant().TrimStart('.');
        value = text.StartsWith('T');
        return value || text.StartsWith('F');
    }

    private static string Compact(ReadOnlySpan<byte> field) =>
        Encoding.ASCII.GetString(field).Replace(" ", string.Empty, StringComparison.Ordinal);

    // How many digits G editing writes before the point of a number, or
    // -1 where it writes the number with an exponent. The limits between
    // one count and the next are a power of ten less half a unit of the
    // last digit written, and they are worked out in the number's own
    // precision and in this order, as the reference compiler's library
    // does: a number next to a limit then falls on the side it falls on
    // there, which rounding its digits does not always say.
    private static int CountPlaces(double size, int digits)
    {
        var top = 1.0;
        for (var index = 0; index < digits; index++)
        {
            top *= 10;
        }

        var edge = 1 - (0.5 / top);
        if (size < 0.1 * edge || top - size <= 0.5)
        {
            return -1;
        }

        var places = 0;
        var power = 1.0;
        while (places < digits && size >= power * edge)
        {
            places++;
            power *= 10;
        }

        return places;
    }

    private static int CountPlaces(float size, int digits)
    {
        var top = 1.0f;
        for (var index = 0; index < digits; index++)
        {
            top *= 10;
        }

        var edge = 1 - (0.5f / top);
        if (size < (float)(0.1 * edge) || top - size <= 0.5f)
        {
            return -1;
        }

        var places = 0;
        var power = 1.0f;
        while (places < digits && size >= power * edge)
        {
            places++;
            power *= 10;
        }

        return places;
    }

    // Sets a number with a point into its field. The zero before the
    // point is optional and goes first when the field is too narrow.
    private static string Pointed(string sign, string whole, string fraction, string tail, int width)
    {
        var rest = "." + fraction + tail;

        // A point with no digit on either side of it is no number, so the
        // zero is written there whether it fits or not.
        if (whole.Length == 0 && (sign.Length + 1 + rest.Length <= width || fraction.Length == 0))
        {
            whole = "0";
        }

        return Field(sign + whole + rest, width);
    }

    // Whether a number is less than ten to a power, as the reference
    // compiler's library asks it for EN: by the number times ten to the
    // power the other way, that power made by multiplying tens.
    private static bool IsBelowPower(double size, int power)
    {
        var tens = 1.0;
        for (var index = Math.Abs(power); index > 0; index--)
        {
            tens *= 10;
        }

        return 1.0 - ((power <= 0 ? tens : 1.0 / tens) * size) > 0;
    }

    private static bool IsBelowPower(float size, int power)
    {
        var tens = 1.0f;
        for (var index = Math.Abs(power); index > 0; index--)
        {
            tens *= 10;
        }

        return 1.0f - ((power <= 0 ? tens : 1.0f / tens) * size) > 0;
    }

    private static string GetSign(double value, bool showsPlus) => double.IsNegative(value) ? "-" : showsPlus ? "+" : string.Empty;

    // The exponent of a number as E and D editing write it: the letter, a
    // sign and two digits, or as many digits as the format gives; three
    // digits where it gives none take the place of the letter. Nothing
    // where the exponent has more digits than there is room for.
    private static string? GetExponentText(int exponent, int exponentDigits, char letter)
    {
        var size = Math.Abs(exponent).ToString(CultureInfo.InvariantCulture);
        var mark = exponent < 0 ? "-" : "+";
        if (exponentDigits > 0)
        {
            return size.Length > exponentDigits ? null : letter + mark + size.PadLeft(exponentDigits, '0');
        }

        return size.Length switch
        {
            <= 2 => letter + mark + size.PadLeft(2, '0'),
            3 => mark + size,
            _ => null,
        };
    }

    private static string NotFinite(double value, int width, bool showsPlus = false)
    {
        if (double.IsNaN(value))
        {
            return Field("NaN", width);
        }

        var sign = value < 0 ? "-" : showsPlus ? "+" : string.Empty;
        return Field(sign.Length + 8 <= width ? sign + "Infinity" : sign + "Inf", width);
    }

    // Puts what is to be written at the right end of its field. A width of
    // zero takes whatever the number needs.
    private static string Field(string text, int width)
    {
        if (width == 0)
        {
            return text;
        }

        return text.Length > width ? new string('*', width) : text.PadLeft(width);
    }

    // Rounds a positive number to so many significant digits, or to so
    // many decimals, and gives the digits kept with the power of ten that
    // makes them the number when a point is put before the first.
    private static (string Digits, int Exponent) Round(double value, int? significant, int? decimals)
    {
        if (value == 0)
        {
            return (new string('0', significant ?? 0), 0);
        }

        // Twenty digits more than could be kept say which way to round in
        // all but the rarest case.
        var first = Split(value.ToString("E20", CultureInfo.InvariantCulture)).Exponent;
        var kept = significant ?? first + decimals!.Value;
        if (kept < 0)
        {
            // Its first digit lies after the last place kept, and not next
            // to it: nothing is left of the number.
            return (string.Empty, 0);
        }

        var (digits, exponent) = Split(value.ToString("E" + (kept + 20).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));

        var tail = digits.AsSpan(kept);
        var up = tail[0] >= '5';
        if (tail[0] == '5' && tail[1..].IndexOfAnyExcept('0') < 0)
        {
            // It looks exactly half way, which twenty digits cannot settle:
            // the number's whole expansion can.
            var exact = Split(value.ToString("E" + ExactDigits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)).Digits.AsSpan(kept);
            var isHalf = exact[0] == '5' && exact[1..].IndexOfAnyExcept('0') < 0;
            up = isHalf ? kept > 0 && (digits[kept - 1] - '0') % 2 == 1 : exact[0] >= '5';
        }

        var result = digits[..kept].ToCharArray();
        if (up)
        {
            var index = kept - 1;
            while (index >= 0 && result[index] == '9')
            {
                result[index--] = '0';
            }

            if (index >= 0)
            {
                result[index]++;
            }
            else
            {
                // Every digit was a nine, or none was kept: the number
                // rounds up to a one in the place before.
                return (significant is null ? "1" + new string(result) : ("1" + new string(result))[..Math.Max(kept, 1)], exponent + 1);
            }
        }

        return (new string(result), exponent);
    }

    // Takes d.ddddE+xx apart into its digits and the power of ten that
    // goes with a point before the first of them.
    private static (string Digits, int Exponent) Split(string scientific)
    {
        var mark = scientific.IndexOf('E', StringComparison.Ordinal);
        var digits = scientific[..mark].Replace(".", string.Empty, StringComparison.Ordinal);
        return (digits, int.Parse(scientific.AsSpan(mark + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) + 1);
    }
}
