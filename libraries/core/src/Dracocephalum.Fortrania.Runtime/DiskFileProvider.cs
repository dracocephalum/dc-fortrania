// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Takes a name for a path on disk, and gives the file there: one that is
/// there, made, replaced, or a scratch file, read and written through the
/// operating system's own handle a record at a time, or through a buffer
/// where the request's treatment gives it one. One may serve any number of
/// contexts on any threads.
/// </summary>
/// <remarks>
/// What is held in memory, what a program may do to a file and how long
/// what is held is kept are the <see cref="FortranIO"/>'s, which reads
/// and writes a disk's file through this provider, and maps one through
/// its handle. Two names are one file where their full paths are one,
/// without regard to case where the file system has none.
/// <para>
/// A file read and written through its handle is the system's to order,
/// a read or a write at a time, between units and contexts alike. One
/// with a buffer is its unit's alone: two units on one file have a buffer
/// each, and one may read what its own held from before the other wrote.
/// So a file is not to be open twice with a buffer while one of the two
/// writes it.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class DiskFileProvider : IFortranFileHandleProvider
{
    // Two spellings of a path that differ in case are one file where the
    // file system does not tell them apart, which is the rule on Windows
    // and macOS and the exception elsewhere.
    private static readonly bool IgnoresCase = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    /// <inheritdoc/>
    public bool Exists(in FortranFileRequest request) => request.Name.Length > 0 && File.Exists(request.Name);

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request)
    {
        var path = Path.GetFullPath(request.Name);
        return IgnoresCase ? path.ToUpperInvariant() : path;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A file that is to be read and written is opened so; one that may
    /// only be read, or is to be kept from changes, is opened only to be
    /// read and has to be there. A file the system lets this program only
    /// read is still opened, to be read.
    /// </remarks>
    public FortranFile Open(in FortranFileRequest request)
    {
        var treatment = request.Treatment;
        var share = treatment.Share switch
        {
            FortranFileShare.None => FileShare.None,
            FortranFileShare.Read => FileShare.Read,
            _ => FileShare.ReadWrite,
        };
        if (treatment.Access != FortranFileAccess.ReadWrite)
        {
            return OpenFile(request.Name, FileMode.Open, FileAccess.Read, share, FileOptions.None, in treatment);
        }

        if (request.Status == FortranFileStatus.Scratch)
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            return OpenFile(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose, in treatment);
        }

        var mode = request.Status switch
        {
            FortranFileStatus.Old => FileMode.Open,
            FortranFileStatus.New => FileMode.CreateNew,
            FortranFileStatus.Replace => FileMode.Create,
            _ => FileMode.OpenOrCreate,
        };

        try
        {
            return OpenFile(request.Name, mode, FileAccess.ReadWrite, share, FileOptions.None, in treatment);
        }
        catch (UnauthorizedAccessException) when (mode == FileMode.Open)
        {
            // A file that may only be read is still a file to read from.
            return OpenFile(request.Name, mode, FileAccess.Read, share, FileOptions.None, in treatment);
        }
    }

    /// <inheritdoc/>
    /// <remarks>A file that is to be kept from changes is not deleted here; the <see cref="FortranIO"/> sees to it.</remarks>
    public void Delete(in FortranFileRequest request)
    {
        if (request.Treatment.Access != FortranFileAccess.ReadWrite)
        {
            throw new UnauthorizedAccessException($"The file {request.Name} is not deleted: it is not one to be written.");
        }

        File.Delete(request.Name);
    }

    /// <inheritdoc/>
    public SafeFileHandle OpenHandle(in FortranFileRequest request, FileAccess access) =>
        File.OpenHandle(request.Name, FileMode.Open, access, FileShare.ReadWrite);

    // The bare handle where there is no buffer, and a buffered stream over
    // it where there is one.
    private static FortranFile OpenFile(string path, FileMode mode, FileAccess access, FileShare share, FileOptions options, in FortranFileTreatment treatment) =>
        treatment.BufferSize == 0
            ? new DiskFile(File.OpenHandle(path, mode, access, share, options), canWrite: access != FileAccess.Read) { ByteOrder = treatment.ByteOrder }
            : new StreamFile(new FileStream(path, mode, access, share, treatment.BufferSize, options)) { ByteOrder = treatment.ByteOrder };

    private sealed class DiskFile(SafeFileHandle handle, bool canWrite) : FortranFile
    {
        public override long Length => RandomAccess.GetLength(handle);

        public override bool CanWrite => canWrite;

        public override int Read(long offset, Span<byte> buffer)
        {
            // The system may hand over fewer bytes than asked for while
            // more are still to come.
            var total = 0;
            while (total < buffer.Length)
            {
                var read = RandomAccess.Read(handle, buffer[total..], offset + total);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => RandomAccess.Write(handle, buffer, offset);

        public override void Truncate(long length) => RandomAccess.SetLength(handle, length);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                handle.Dispose();
            }
        }
    }
}
