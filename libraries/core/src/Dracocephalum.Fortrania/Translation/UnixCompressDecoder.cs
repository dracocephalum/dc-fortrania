namespace Dracocephalum.Fortrania.Translation;

/// <summary>
/// Expands what the <c>compress</c> program of Unix wrote, a file whose
/// name ends in <c>.Z</c>. Archives of FORTRAN from the years of the
/// language are still handed out so, and the platform reads the formats
/// that came after it and not this one.
/// </summary>
/// <remarks>
/// <para>
/// The format is a table of strings built as the data is read, after
/// Lempel, Ziv and Welch. The file is codes, each a byte or the number of
/// a string seen before, and each code read adds the string before it
/// with the first byte of this one to the table. Codes are nine bits wide
/// at first and a bit wider whenever the table outgrows the width, up to
/// a width the file's third byte gives, sixteen at most. Code 256 empties
/// the table, where the file says it may.
/// </para>
/// <para>
/// One thing is not in the scheme and is in every file: the program wrote
/// codes eight at a time, and when the width changed, or the table was
/// emptied, it left the rest of the eight it was writing unused. So the
/// bytes up to the next whole eight codes of the old width are passed
/// over at each change.
/// </para>
/// </remarks>
internal static class UnixCompressDecoder
{
    private const int FirstMagicByte = 0x1F;
    private const int SecondMagicByte = 0x9D;
    private const int WidthMask = 0x1F;
    private const int MayEmptyFlag = 0x80;
    private const int FirstWidth = 9;
    private const int WidestWidth = 16;
    private const int EmptyCode = 256;

    /// <summary>Expands a compressed file.</summary>
    /// <param name="input">The file, from its first byte.</param>
    /// <param name="output">Where what it holds is written.</param>
    /// <exception cref="InvalidDataException">The file is not one <c>compress</c> wrote, or is damaged.</exception>
    public static void Decompress(Stream input, Stream output)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        using var buffered = new MemoryStream();
        input.CopyTo(buffered);
        var data = buffered.GetBuffer().AsSpan(0, (int)buffered.Length);
        if (data.Length < 3 || data[0] != FirstMagicByte || data[1] != SecondMagicByte)
        {
            throw new InvalidDataException("The file does not begin as one the compress program wrote does.");
        }

        var widest = data[2] & WidthMask;
        var mayEmpty = (data[2] & MayEmptyFlag) != 0;
        if (widest is < FirstWidth or > WidestWidth)
        {
            throw new InvalidDataException($"The file says its codes are up to {widest} bits wide; they are 9 to 16.");
        }

        if (data.Length == 3)
        {
            return;
        }

        // The string a code stands for is the string of its prefix and
        // one byte more. A string is read last byte first, and turned.
        var prefix = new ushort[1 << WidestWidth];
        var suffix = new byte[1 << WidestWidth];
        var match = new byte[1 << WidestWidth];
        var written = new byte[1 << WidestWidth];
        var pending = 0;

        var width = FirstWidth;
        var mask = (1 << FirstWidth) - 1;

        // The last code the table has: 256 is taken where it empties.
        var last = mayEmpty ? EmptyCode : EmptyCode - 1;
        var next = 3;
        var mark = 3;
        long bits = 0;
        var heldBits = 0;
        var previous = -1;
        var first = 0;

        while (true)
        {
            // The table has outgrown the width: codes are a bit wider
            // from here, after the rest of the eight being written.
            if (last >= mask && width < widest)
            {
                if (!SkipToWholeGroup(data.Length, width, mark, ref next))
                {
                    break;
                }

                bits = 0;
                heldBits = 0;
                mark = next;
                width++;
                mask = (mask << 1) | 1;
            }

            if (next == data.Length)
            {
                break;
            }

            while (heldBits < width)
            {
                if (next == data.Length)
                {
                    // Bits left that are no whole code end the file.
                    Flush();
                    return;
                }

                bits |= (long)data[next++] << heldBits;
                heldBits += 8;
            }

            var code = (int)(bits & mask);
            bits >>= width;
            heldBits -= width;

            if (code == EmptyCode && mayEmpty)
            {
                if (!SkipToWholeGroup(data.Length, width, mark, ref next))
                {
                    break;
                }

                bits = 0;
                heldBits = 0;
                mark = next;
                width = FirstWidth;
                mask = (1 << FirstWidth) - 1;
                last = EmptyCode - 1;
                continue;
            }

            if (previous < 0)
            {
                // The first code of the file is a byte.
                if (code > byte.MaxValue)
                {
                    throw new InvalidDataException("The compressed file begins with a code that is no byte.");
                }

                previous = code;
                first = code;
                Write((byte)code);
                continue;
            }

            var length = 0;
            var entry = code;
            if (code > last)
            {
                // The one code that may be read before it is in the
                // table: the string before it and that string's first
                // byte again.
                if (code != last + 1 || previous > last)
                {
                    throw new InvalidDataException("The compressed file has a code that nothing before it defines.");
                }

                match[length++] = (byte)first;
                entry = previous;
            }

            while (entry > byte.MaxValue)
            {
                match[length++] = suffix[entry];
                entry = prefix[entry];
            }

            match[length++] = (byte)entry;
            first = entry;

            if (last < mask)
            {
                last++;
                prefix[last] = (ushort)previous;
                suffix[last] = (byte)first;
            }

            previous = code;
            while (length > 0)
            {
                Write(match[--length]);
            }
        }

        Flush();

        void Write(byte value)
        {
            written[pending++] = value;
            if (pending == written.Length)
            {
                Flush();
            }
        }

        void Flush()
        {
            output.Write(written, 0, pending);
            pending = 0;
        }
    }

    // Passes over what is left of the eight codes being written when the
    // width changes, and tells whether the file goes on after them.
    private static bool SkipToWholeGroup(int length, int width, int mark, ref int next)
    {
        // Eight codes of a width are as many bytes as the width has bits.
        var over = (next - mark) % width;
        if (over == 0)
        {
            return true;
        }

        var skipped = width - over;
        if (skipped >= length - next)
        {
            return false;
        }

        next += skipped;
        return true;
    }
}
