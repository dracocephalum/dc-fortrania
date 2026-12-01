// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A <see cref="FortranFile"/> as a stream to read, for a host that takes
/// what a program left in a file: saves it, sends it on, or hands it to
/// anything that reads a stream. It is the other way round from
/// <see cref="StreamFile"/>, which takes a stream for a file.
/// </summary>
/// <remarks>
/// A file keeps no position, so the stream has one of its own, which
/// begins at the file's start whatever a program last did with the file. It
/// reads what the file holds when it is asked, a part at a time, and holds
/// no copy. It cannot be written, and is not safe for several threads, as
/// no stream is.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranFileStream : Stream
{
    private readonly FortranFile _file;
    private readonly bool _leaveOpen;
    private long _position;
    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="FortranFileStream"/> class.</summary>
    /// <param name="file">The file to read, which can be read at any position.</param>
    /// <param name="leaveOpen">Whether the file is left as it is when the stream is disposed; unless this says so it is disposed with it.</param>
    /// <exception cref="ArgumentException">The file takes bytes only in the order they come.</exception>
    public FortranFileStream(FortranFile file, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!file.CanSeek)
        {
            throw new ArgumentException("A file that takes bytes only in the order they come has no start to read from.", nameof(file));
        }

        _file = file;
        _leaveOpen = leaveOpen;
    }

    /// <inheritdoc/>
    public override bool CanRead => !_isDisposed;

    /// <inheritdoc/>
    public override bool CanSeek => !_isDisposed;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return _file.Length;
        }
    }

    /// <inheritdoc/>
    public override long Position
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return _position;
        }

        set
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        var read = _file.Read(_position, buffer);
        _position += read;
        return read;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        var position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _file.Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "There are three places to seek from."),
        };

        if (position < 0)
        {
            throw new IOException("A stream has no position before its start.");
        }

        _position = position;
        return position;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException("A file is given as a stream to read.");

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("A file is given as a stream to read.");

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_isDisposed && !_leaveOpen)
        {
            _file.Dispose();
        }

        _isDisposed = true;
        base.Dispose(disposing);
    }
}
