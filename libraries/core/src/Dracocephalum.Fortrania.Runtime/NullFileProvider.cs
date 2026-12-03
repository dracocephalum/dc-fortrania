// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A provider with no files, as the null device is a file with nothing in
/// it. Under <see cref="FortranFileAccess.CopyOnWrite"/> it makes a
/// <see cref="FortranIO"/> whose files are only those its programs make,
/// held in the <see cref="FortranIO"/>'s memory; under anything else what
/// is written is dropped.
/// </summary>
/// <remarks>
/// <para>
/// No file is ever there, so an <c>OPEN</c> of one that has to be fails as
/// on a disk that has none, and an <c>INQUIRE</c> finds none. A file
/// opened to be made is one that drops what is written to it and is at
/// its end when read; under <see cref="FortranFileAccess.CopyOnWrite"/>
/// the <see cref="FortranIO"/> asks for none, and holds what is written
/// itself. A name is the file's whole identity, as it is spelled.
/// </para>
/// <para>
/// What a <see cref="FortranIO"/> holds of a file it made is kept after
/// the last unit is closed only where the settings say,
/// <see cref="FortranFileMemoryRetention.UntilCleared"/>; under
/// <see cref="FortranFileMemoryRetention.UntilClosed"/> a file a program
/// made, closed and opened again is not there, since nothing is anywhere
/// else. It has nothing to map, so a rule that maps its files is refused
/// when the <see cref="FortranIO"/> is made. It holds nothing, and may be
/// asked by any number of contexts on any threads.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class NullFileProvider : IFortranFileProvider
{
    // It keeps nothing, so the one there is serves every OPEN.
    private static readonly FortranFile Discarding = new DiscardingFile();

    /// <inheritdoc/>
    public bool Exists(in FortranFileRequest request) => false;

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request) => request.Name;

    /// <inheritdoc/>
    public FortranFile Open(in FortranFileRequest request)
    {
        if (request.Status == FortranFileStatus.Old)
        {
            throw new FileNotFoundException($"There is no file {request.Name}: no file is ever there.", request.Name);
        }

        return Discarding;
    }

    /// <inheritdoc/>
    /// <remarks>There is nothing to delete, so nothing is done.</remarks>
    public void Delete(in FortranFileRequest request)
    {
    }

    // The null device as a file: what is written is dropped, a read finds
    // the end, and it can be read and written at any position, so that a
    // unit opened for direct access is one as well as a sequential one.
    // The screen's, FortranFile.Null, takes bytes in order alone.
    private sealed class DiscardingFile : FortranFile
    {
        public override long Length => 0;

        public override bool CanWrite => true;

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
