// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Buffers;
using System.IO;
using System.Text;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A writer of text, taken for a file that is written and never read: a
/// console's output, or a writer of a host's. It takes bytes in the order
/// they come and turns them into characters, so it cannot seek, and the
/// position it is given means nothing to it.
/// </summary>
/// <remarks>
/// A character whose bytes come in two calls is written when the second
/// has come. The writer is the caller's: it is neither flushed nor
/// disposed when the file is, only at <see cref="Flush"/>. Like a context
/// it serves one caller at a time.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class TextWriterFile : FortranFile
{
    private readonly TextWriter _writer;
    private readonly Encoding _encoding;
    private readonly Decoder _decoder;

    // Whether a byte below 128 is that character and nothing else in the
    // encoding, so that a run of such bytes needs no decoder.
    private readonly bool _keepsAscii;

    // Whether the last bytes written may have ended inside a character,
    // the rest of which the decoder is waiting for.
    private bool _isInsideCharacter;

    // Grows to the longest run of bytes written in one call.
    private char[] _characters = new char[256];

    /// <summary>Initializes a new instance of the <see cref="TextWriterFile"/> class.</summary>
    /// <param name="writer">Where the text goes.</param>
    /// <param name="encoding">How the program's bytes stand for characters; UTF-8, of which ASCII is a part, when left <see langword="null"/>.</param>
    public TextWriterFile(TextWriter writer, Encoding? encoding = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
        _encoding = encoding ?? Encoding.UTF8;
        _decoder = _encoding.GetDecoder();
        _keepsAscii = _encoding.CodePage is 65001 or 20127 or 28591;
    }

    /// <inheritdoc/>
    public override long Length => 0;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer) => 0;

    /// <inheritdoc/>
    public override void Write(long offset, ReadOnlySpan<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return;
        }

        var most = _encoding.GetMaxCharCount(buffer.Length);
        if (most > _characters.Length)
        {
            _characters = new char[Math.Max(most, _characters.Length * 2)];
        }

        // Nearly every line a program writes is ASCII, which is widened
        // and not decoded: UTF-8, ASCII and Latin-1 all have it as it is.
        // Anything else goes through the decoder, which keeps the start
        // of a character whose rest comes with the next call.
        if (_keepsAscii && !_isInsideCharacter && Ascii.ToUtf16(buffer, _characters, out var widened) == OperationStatus.Done)
        {
            _writer.Write(_characters.AsSpan(0, widened));
            return;
        }

        var count = _decoder.GetChars(buffer, _characters, flush: false);
        _isInsideCharacter = buffer[^1] >= 0x80;
        _writer.Write(_characters.AsSpan(0, count));
    }

    /// <inheritdoc/>
    public override void Truncate(long length)
    {
        // What was written cannot be taken back.
    }

    /// <inheritdoc/>
    public override void Flush() => _writer.Flush();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // The writer is the caller's.
    }
}
