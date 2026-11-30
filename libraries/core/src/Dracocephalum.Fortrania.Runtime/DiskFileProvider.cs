// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// Takes a name for a path on disk. Unless it is given a buffer,
/// <see cref="BufferSize"/>, a file is read and written through the
/// operating system's own handle, a record at a time with nothing in
/// between, and may be open in other units and other programs at once. It
/// takes every request for a file it is asked about, and none for the
/// screen or keyboard, so it stands last among the
/// providers of a <see cref="FortranIO"/>, and keeps nothing, so one may
/// serve any number of contexts on any threads.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class DiskFileProvider : IFortranFileProvider
{
    // Two spellings of a path that differ in case are one file where the
    // file system does not tell them apart, which is the rule on Windows
    // and macOS and the exception elsewhere.
    private static readonly bool IgnoresCase = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    private readonly int _bufferSize;

    /// <summary>
    /// Gets the bytes of the buffer each file is given; zero, which it is
    /// unless set, for none. With a buffer a file is opened as a buffered
    /// stream: several short records then cost one call to the system
    /// between them, which suits a file written in sequence, a log say.
    /// </summary>
    /// <remarks>
    /// What is written reaches the file when the buffer fills, when the
    /// unit is closed, and at <see cref="FortranIOContext.Flush"/>, so
    /// until then no other program sees it and a program that stops
    /// without closing loses it. Each opening has a buffer of its own, so
    /// a file must not be open twice while one of the two writes it.
    /// Which files get one is a matter of where a provider with a buffer
    /// stands among the others, and of the condition it was added with.
    /// </remarks>
    public int BufferSize
    {
        get
        {
            return _bufferSize;
        }

        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _bufferSize = value;
        }
    }

    /// <inheritdoc/>
    public bool CanProvide(in FortranFileRequest request) => request.StandardUnit == FortranStandardUnit.None;

    /// <inheritdoc/>
    public bool Exists(in FortranFileRequest request) => File.Exists(request.Name);

    /// <inheritdoc/>
    public string Identify(in FortranFileRequest request)
    {
        var path = Path.GetFullPath(request.Name);
        return IgnoresCase ? path.ToUpperInvariant() : path;
    }

    /// <inheritdoc/>
    public FortranFile Open(in FortranFileRequest request)
    {
        if (request.Status == FortranFileStatus.Scratch)
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            return OpenFile(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose);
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
            return OpenFile(request.Name, mode, FileAccess.ReadWrite, FileShare.ReadWrite, FileOptions.None);
        }
        catch (UnauthorizedAccessException) when (mode == FileMode.Open)
        {
            // A file that may only be read is still a file to read from.
            return OpenFile(request.Name, mode, FileAccess.Read, FileShare.ReadWrite, FileOptions.None);
        }
    }

    /// <summary>
    /// Gets the order every file this provider gives holds the bytes of
    /// its numbers in; <see cref="FortranByteOrder.Default"/>, which it is
    /// unless set, leaves it to the <c>OPEN</c> and the context. Which
    /// files are of an order is a matter of where a provider that says one
    /// stands among the others, and of the condition it was added with.
    /// </summary>
    public FortranByteOrder ByteOrder { get; init; }

    /// <inheritdoc/>
    public void Delete(in FortranFileRequest request) => File.Delete(request.Name);

    // The bare handle where there is no buffer, and a buffered stream over
    // it where there is one.
    private FortranFile OpenFile(string path, FileMode mode, FileAccess access, FileShare share, FileOptions options) =>
        _bufferSize == 0
            ? new DiskFile(File.OpenHandle(path, mode, access, share, options), canWrite: access != FileAccess.Read) { ByteOrder = ByteOrder }
            : new StreamFile(new FileStream(path, mode, access, share, _bufferSize, options)) { ByteOrder = ByteOrder };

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
