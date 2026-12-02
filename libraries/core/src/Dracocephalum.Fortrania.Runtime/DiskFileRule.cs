// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// How a <see cref="DiskFileProvider"/> treats some of its files: which
/// files, and how each of those is read, what a program may do to it and
/// how long it is kept in memory. A provider has a list of them,
/// <see cref="DiskFileProvider.Rules"/>, and a file is treated by the
/// first that takes it, or as the provider's own properties say where
/// none does.
/// </summary>
/// <remarks>
/// One provider with rules has one account of the disk: a file is one
/// file however a program spells its name, and is treated one way. Two
/// providers that each took some of a disk's files would each keep their
/// own, and a file that reached both would be two.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed record DiskFileRule
{
    /// <summary>Initializes a new instance of the <see cref="DiskFileRule"/> class.</summary>
    /// <param name="condition">Which requests for a file the rule takes.</param>
    public DiskFileRule(FortranFileRequestPredicate condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        Condition = condition;
    }

    /// <summary>Gets which requests for a file the rule takes.</summary>
    public FortranFileRequestPredicate Condition { get; }

    /// <summary>Gets what a file has in memory while a program reads it; nothing unless set.</summary>
    public FortranFileMemoryMode MemoryMode { get; init; }

    /// <summary>Gets what a program may do to a file; read and write it unless set.</summary>
    public FortranFileAccess Access { get; init; }

    /// <summary>Gets how long what is held of a file in memory is kept; until its last unit is closed unless set.</summary>
    public FortranFileMemoryRetention MemoryRetention { get; init; }

    /// <summary>Gets the bytes of the buffer a file read from the disk is given; none unless set.</summary>
    public int BufferSize { get; init; }

    /// <summary>Gets the order a file holds the bytes of its numbers in; left to the <c>OPEN</c> and the context unless set.</summary>
    public FortranByteOrder ByteOrder { get; init; }

    /// <summary>
    /// Makes a rule for every file in a folder and in the folders under
    /// it, however a program spells the path: the full paths are compared,
    /// without regard to case where the file system has none.
    /// </summary>
    /// <param name="path">The folder, in full or from the working directory.</param>
    /// <returns>The rule, to be given its settings by <c>with</c>.</returns>
    public static DiskFileRule ForDirectory(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return new DiskFileRule((in FortranFileRequest request) =>
            request.Name.Length > 0 && Path.GetFullPath(request.Name).StartsWith(folder, comparison));
    }
}
