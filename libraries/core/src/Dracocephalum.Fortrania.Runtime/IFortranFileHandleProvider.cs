// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.IO;
using Microsoft.Win32.SafeHandles;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A provider whose files are the operating system's, which gives the
/// system's handle of one. A file is mapped into memory only from such a
/// provider, and a snapshot that is kept is known to be out of date by the
/// time the file was last written.
/// </summary>
/// <remarks>
/// A <see cref="FortranIO"/> refuses, when it is made, a rule or options
/// that would map the files of a provider that is not one of these.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
interface IFortranFileHandleProvider : IFortranFileProvider
{
    /// <summary>Opens the operating system's handle of a file that is there, shared for reading and writing with whoever else has it.</summary>
    /// <param name="request">Which file, and which statement of which program asks.</param>
    /// <param name="access">Whether it is to be read, or read and written.</param>
    /// <returns>The handle, the caller's to dispose.</returns>
    SafeFileHandle OpenHandle(in FortranFileRequest request, FileAccess access);
}
