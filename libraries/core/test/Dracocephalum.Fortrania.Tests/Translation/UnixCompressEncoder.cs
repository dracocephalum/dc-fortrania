namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// Writes what the <c>compress</c> program of Unix writes, for tests of
/// what reads it: the platform has no writer of the format. It writes as
/// that program does, codes of nine bits that widen to sixteen, and what
/// is left of eight codes unused where the width changes; it never
/// empties its table, which the format allows.
/// </summary>
internal static class UnixCompressEncoder
{
    private const int FirstWidth = 9;
    private const int WidestWidth = 16;
    private const int FirstFreeCode = 257;

    /// <summary>Compresses bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The file the program would write of them.</returns>
    public static byte[] Compress(ReadOnlySpan<byte> data)
    {
        // The two bytes every such file begins with, and a third that
        // says codes are up to sixteen bits and code 256 is kept back.
        var output = new List<byte> { 0x1F, 0x9D, 0x80 | WidestWidth };
        if (data.IsEmpty)
        {
            return [.. output];
        }

        var table = new Dictionary<int, int>();
        var free = FirstFreeCode;
        var width = FirstWidth;
        var mask = (1 << FirstWidth) - 1;
        var mark = output.Count;
        long bits = 0;
        var held = 0;
        int current = data[0];

        for (var index = 1; index <= data.Length; index++)
        {
            if (index < data.Length && table.TryGetValue((current << 8) | data[index], out var longer))
            {
                current = longer;
                continue;
            }

            bits |= (long)current << held;
            held += width;
            while (held >= 8)
            {
                output.Add((byte)bits);
                bits >>= 8;
                held -= 8;
            }

            if (index == data.Length)
            {
                break;
            }

            // The table has outgrown the width: what is left of the
            // eight codes being written stays unused, and codes are a
            // bit wider from here.
            if (free > mask && width < WidestWidth)
            {
                if (held > 0)
                {
                    output.Add((byte)bits);
                    bits = 0;
                    held = 0;
                }

                while ((output.Count - mark) % width != 0)
                {
                    output.Add(0);
                }

                mark = output.Count;
                width++;
                mask = (mask << 1) | 1;
            }

            if (free < 1 << WidestWidth)
            {
                table[(current << 8) | data[index]] = free++;
            }

            current = data[index];
        }

        if (held > 0)
        {
            output.Add((byte)bits);
        }

        return [.. output];
    }
}
