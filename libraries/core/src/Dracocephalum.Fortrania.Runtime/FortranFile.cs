// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What is behind a unit: bytes that can be read and written at any
/// position. It keeps no position of its own, so every transfer says where.
/// </summary>
/// <remarks>
/// It is one opening's own. A provider gives a new one for each
/// <c>OPEN</c>, also where the bytes behind two of them are the same, so
/// that a file can keep what its request said and always knows who is
/// asking. It is called once for a record that is unformatted, and once for
/// a block read or a line written that is formatted; never for an item.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract class FortranFile : IDisposable
{
    /// <summary>Gets the number of bytes in the file.</summary>
    public abstract long Length { get; }

    /// <summary>Gets a value indicating whether the file can be written.</summary>
    public abstract bool CanWrite { get; }

    /// <summary>
    /// Gets a value indicating whether the file can be read and written at
    /// any position, which every file can unless it says otherwise. One that
    /// cannot takes bytes in the order they come, a console or a pipe say,
    /// and is given positions that mean nothing to it.
    /// </summary>
    /// <remarks>
    /// The runtime does not read it yet, and treats every file as one that
    /// can. It is here so that a file written today says what it is when
    /// the screen and keyboard become files.
    /// </remarks>
    public virtual bool CanSeek => true;

    /// <summary>Reads bytes from a position.</summary>
    /// <param name="offset">The position of the first byte, counted from zero.</param>
    /// <param name="buffer">Where the bytes go.</param>
    /// <returns>
    /// The number of bytes read: fewer than asked for only where the file
    /// ends first, and zero at its end or past it.
    /// </returns>
    public abstract int Read(long offset, Span<byte> buffer);

    /// <summary>Writes bytes at a position, making the file longer where it has to be.</summary>
    /// <param name="offset">The position of the first byte, counted from zero.</param>
    /// <param name="buffer">The bytes.</param>
    public abstract void Write(long offset, ReadOnlySpan<byte> buffer);

    /// <summary>Makes the file end at a position, dropping what lies after it.</summary>
    /// <param name="length">The number of bytes the file is to have.</param>
    public abstract void Truncate(long length);

    /// <summary>
    /// Hands on what the file was given to write and still holds, so that
    /// whoever else reads the file sees it. A file that holds nothing back,
    /// which is most, does nothing.
    /// </summary>
    public virtual void Flush()
    {
    }

    /// <summary>Releases what the file holds.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases what the file holds.</summary>
    /// <param name="disposing">Whether it is called from <see cref="Dispose()"/>.</param>
    protected abstract void Dispose(bool disposing);
}
