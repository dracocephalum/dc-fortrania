// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.IO;
using System.Text;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A reader of text, taken for a file that is read and never written: a
/// console's input, or a reader of a host's. It gives its lines in the
/// order they come, as bytes, so it cannot seek, and the position it is
/// given means nothing to it.
/// </summary>
/// <remarks>
/// A read gives one line at most, with a line feed after it, and asks the
/// reader for no more than that line, so that nothing is taken from a
/// keyboard before the program wants it. The reader is the caller's and is
/// not disposed with the file. Like a context it serves one caller at a
/// time.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class TextReaderFile : FortranFile
{
    private readonly TextReader _reader;
    private readonly Encoding _encoding;

    // The line last read, as bytes, and how much of it has been given.
    private byte[] _line = new byte[256];
    private int _lineLength;
    private int _given;

    /// <summary>Initializes a new instance of the <see cref="TextReaderFile"/> class.</summary>
    /// <param name="reader">Where the text comes from.</param>
    /// <param name="encoding">How characters are to stand as the program's bytes; UTF-8, of which ASCII is a part, when left <see langword="null"/>.</param>
    public TextReaderFile(TextReader reader, Encoding? encoding = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
        _encoding = encoding ?? Encoding.UTF8;
    }

    /// <inheritdoc/>
    public override long Length => 0;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        if (_given == _lineLength)
        {
            if (_reader.ReadLine() is not { } line)
            {
                return 0;
            }

            var most = _encoding.GetMaxByteCount(line.Length) + 1;
            if (most > _line.Length)
            {
                _line = new byte[Math.Max(most, _line.Length * 2)];
            }

            _lineLength = _encoding.GetBytes(line, _line);
            _line[_lineLength++] = (byte)'\n';
            _given = 0;
        }

        var count = Math.Min(buffer.Length, _lineLength - _given);
        _line.AsSpan(_given, count).CopyTo(buffer);
        _given += count;
        return count;
    }

    /// <inheritdoc/>
    public override void Write(long offset, ReadOnlySpan<byte> buffer) =>
        throw new NotSupportedException("A reader of text taken for a file cannot be written.");

    /// <inheritdoc/>
    public override void Truncate(long length) =>
        throw new NotSupportedException("A reader of text taken for a file cannot be written.");

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // The reader is the caller's.
    }
}
