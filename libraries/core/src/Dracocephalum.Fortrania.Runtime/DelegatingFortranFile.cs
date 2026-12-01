// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A file that hands every call on to another, for a host to derive from
/// and override what it wants done at each: the bytes of every record
/// counted, say, or checked. A provider that wraps another gives one
/// around the file the other opened.
/// </summary>
/// <remarks>
/// It adds a call to every record read or written and every block or line
/// of text, never to an item. Disposing it disposes the file it wraps.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract class DelegatingFortranFile : FortranFile
{
    /// <summary>Initializes a new instance of the <see cref="DelegatingFortranFile"/> class.</summary>
    /// <param name="inner">The file every call is handed on to, which is disposed with this one.</param>
    protected DelegatingFortranFile(FortranFile inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        Inner = inner;
        ByteOrder = inner.ByteOrder;
    }

    /// <summary>Gets the file every call is handed on to.</summary>
    public FortranFile Inner { get; }

    /// <inheritdoc/>
    public override long Length => Inner.Length;

    /// <inheritdoc/>
    public override bool CanWrite => Inner.CanWrite;

    /// <inheritdoc/>
    public override bool CanSeek => Inner.CanSeek;

    /// <inheritdoc/>
    public override bool HasOtherConnections => Inner.HasOtherConnections;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer) => Inner.Read(offset, buffer);

    /// <inheritdoc/>
    public override void Write(long offset, ReadOnlySpan<byte> buffer) => Inner.Write(offset, buffer);

    /// <inheritdoc/>
    public override void Truncate(long length) => Inner.Truncate(length);

    /// <inheritdoc/>
    public override void Flush() => Inner.Flush();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Inner.Dispose();
        }
    }
}
