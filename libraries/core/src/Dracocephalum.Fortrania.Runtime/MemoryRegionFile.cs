// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A region of memory that does not move, taken for a file: an address,
/// a length, whether it may be written, and an owner that keeps the
/// memory there and is disposed with the file. It is what a snapshot
/// of a file on disk and a file mapped into memory are, and what a host makes of memory
/// of its own. A read is a copy from the region, with no call to the
/// system.
/// </summary>
/// <remarks>
/// It keeps no position, so a region that is only read may be behind units
/// of any number of contexts at once, on any threads, each with a file of
/// its own over it. A region keeps its length: a write past its end is
/// refused, and so is cutting it off anywhere but there. The memory has to
/// stay where it is, and as it is where it is only read, until the file is
/// disposed; the owner is what gives it back.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class MemoryRegionFile : FortranFile
{
    private readonly byte* _address;
    private readonly long _length;
    private readonly bool _canWrite;
    private IDisposable? _owner;

    // Open, disposed, or given back by whoever holds the memory while the
    // file was still open, where a read or a write fails as one of the
    // file would. One value, so that a read looks once, as it did when
    // the file could only be disposed.
    private State _state;

    /// <summary>Initializes a new instance of the <see cref="MemoryRegionFile"/> class.</summary>
    /// <param name="address">The first byte of the region; not read where <paramref name="length"/> is zero.</param>
    /// <param name="length">The bytes in the region.</param>
    /// <param name="canWrite">Whether the region may be written; it may not unless this says so.</param>
    /// <param name="owner">What keeps the memory where it is, disposed once when the file is; <see langword="null"/> where the caller sees to that.</param>
    public MemoryRegionFile(byte* address, long length, bool canWrite = false, IDisposable? owner = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (length > 0 && address == null)
        {
            throw new ArgumentNullException(nameof(address));
        }

        _address = address;
        _length = length;
        _canWrite = canWrite;
        _owner = owner;
    }

    /// <summary>Gets the first byte of the region.</summary>
    public byte* Address => _address;

    /// <inheritdoc/>
    public override long Length => _length;

    /// <inheritdoc/>
    public override bool CanWrite => _canWrite;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        if (_state != State.Open)
        {
            ThrowNotOpen();
        }

        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (offset >= _length)
        {
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, _length - offset);
        new ReadOnlySpan<byte>(_address + offset, count).CopyTo(buffer);
        return count;
    }

    /// <inheritdoc/>
    public override void Write(long offset, ReadOnlySpan<byte> buffer)
    {
        if (_state != State.Open)
        {
            ThrowNotOpen();
        }

        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (!_canWrite)
        {
            throw new NotSupportedException("A region of memory held for reading cannot be written.");
        }

        if (buffer.Length > _length - offset)
        {
            throw new IOException($"A write of {buffer.Length} bytes at {offset} runs past a region of memory of {_length} bytes, which keeps its length.");
        }

        buffer.CopyTo(new Span<byte>(_address + offset, buffer.Length));
    }

    /// <inheritdoc/>
    public override void Truncate(long length)
    {
        if (_state != State.Open)
        {
            ThrowNotOpen();
        }

        if (length != _length)
        {
            throw new NotSupportedException($"A region of memory of {_length} bytes keeps its length, and cannot be cut off at {length}.");
        }
    }

    // Called by whoever holds the memory, before it gives the memory back
    // under a unit that is still open, and while no statement runs: from
    // here on nothing of the region is read.
    internal void Revoke()
    {
        if (_state == State.Open)
        {
            _state = State.Revoked;
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _state = State.Disposed;
        if (disposing)
        {
            Interlocked.Exchange(ref _owner, null)?.Dispose();
        }
    }

    // Kept out of the members that call it, so that they stay small
    // enough to be inlined where they are called.
    [DoesNotReturn]
    private void ThrowNotOpen()
    {
        ObjectDisposedException.ThrowIf(_state == State.Disposed, this);
        throw new IOException("The memory the file was held in was given back, with the FortranIO it was opened through.");
    }

    private enum State
    {
        Open,
        Disposed,
        Revoked,
    }
}
