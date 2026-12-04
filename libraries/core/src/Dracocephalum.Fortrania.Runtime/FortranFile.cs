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
/// One context calls it, one caller at a time. Where the bytes behind it
/// are shared with another context's file, both keep to what the design
/// has under <i>What several threads may do at once is one boundary</i>:
/// whatever the two do, neither reads or writes memory that is not the
/// file's.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract class FortranFile : IDisposable
{
    /// <summary>
    /// Gets the null device: a file that drops what is written to it and is
    /// at its end when read, at any position, as
    /// <see cref="System.IO.Stream.Null"/> is among streams. It is what a
    /// provider gives for a file nobody wants kept,
    /// <see cref="NullFileProvider"/>'s among them. It keeps nothing, so the
    /// one there is serves everyone.
    /// </summary>
    public static FortranFile Null { get; } = new NullFile(canSeek: true);

    /// <summary>
    /// Gets a console that is not there: what is written to it is dropped
    /// and a read finds the end, and it takes bytes in order alone, as a
    /// console does, <see cref="CanSeek"/>. It is what the screen and the
    /// keyboard are where nothing gives them, so that a program does on
    /// them what it would do on a console, and what a provider gives for
    /// them where it wants nothing shown.
    /// </summary>
    public static FortranFile NullConsole { get; } = new NullFile(canSeek: false);

    /// <summary>
    /// Gets the order the file holds the bytes of its numbers in, where
    /// whoever gives the file knows it; <see cref="FortranByteOrder.Default"/>,
    /// which it is unless set, leaves it to the <c>OPEN</c> and the
    /// context. It is set when the file is made, and the runtime asks for
    /// it once, when the file is opened.
    /// </summary>
    public FortranByteOrder ByteOrder { get; init; }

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
    /// A file that cannot is for text in sequence and nothing else: an
    /// <c>OPEN</c> for direct access is refused. It is read a line at a
    /// time: a read may give fewer bytes than asked while more are to
    /// come, and gives none only at the end; the runtime asks again only
    /// when it holds no whole line, so that nothing is taken before the
    /// program wants it. It is never cut off after what was written, a
    /// <c>REWIND</c> leaves it as it is, and a <c>BACKSPACE</c> is refused.
    /// The runtime asks for this once, when the file is opened.
    /// </remarks>
    public virtual bool CanSeek => true;

    /// <summary>
    /// Gets a value indicating whether what is behind the file is behind
    /// another one too, of this context or any other: a second unit on a
    /// file its provider keeps one copy of. It is not unless a file says
    /// so, and a file on the disk does not know.
    /// </summary>
    public virtual bool HasOtherConnections => false;

    /// <summary>
    /// Gets a value indicating whether the file itself sees to it that a
    /// read sees each write to it whole, whoever writes, and that two
    /// writes come one after the other. It is not unless a file says so.
    /// </summary>
    /// <remarks>
    /// A <see cref="FortranIO"/> that is synchronized puts a file that does
    /// not say so inside one that does, <see cref="FortranIOOptions.IsSynchronized"/>,
    /// and leaves one that says so as it is. One that wraps another says so
    /// only where it does so itself: a wrapper may make one write of two.
    /// </remarks>
    public virtual bool IsSynchronized => false;

    /// <summary>Reads bytes from a position.</summary>
    /// <param name="offset">The position of the first byte, counted from zero.</param>
    /// <param name="buffer">Where the bytes go.</param>
    /// <returns>
    /// The number of bytes read: fewer than asked for only where the file
    /// ends first, and zero at its end or past it. A file that cannot
    /// seek, <see cref="CanSeek"/>, may give fewer while more are to come.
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

    private sealed class NullFile(bool canSeek) : FortranFile
    {
        public override long Length => 0;

        public override bool CanWrite => true;

        public override bool CanSeek => canSeek;

        public override int Read(long offset, Span<byte> buffer) => 0;

        public override void Write(long offset, ReadOnlySpan<byte> buffer)
        {
        }

        public override void Truncate(long length)
        {
        }

        protected override void Dispose(bool disposing)
        {
        }
    }
}
