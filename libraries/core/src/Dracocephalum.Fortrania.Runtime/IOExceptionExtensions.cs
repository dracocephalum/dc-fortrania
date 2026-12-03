// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What an <see cref="IOException"/> says of why a file could not be
/// written, where a statement's status tells it apart.
/// </summary>
internal static class IOExceptionExtensions
{
    // A disk with no room left, as Windows says it, which the runtime's
    // own files that are full say on every system.
    internal const int DiskFullResult = unchecked((int)0x80070070);

    // The same of a file's handle, as Windows says it too.
    private const int HandleDiskFullResult = unchecked((int)0x80070027);

    // ENOSPC, which .NET gives as the exception's HResult on the systems
    // where it is the system's own number for the error.
    private const int NoSpaceNumber = 28;

    // Whether the file could not be written for want of room.
    public static bool IsDiskFull(this IOException exception) =>
        exception.HResult is DiskFullResult or HandleDiskFullResult
        || (!OperatingSystem.IsWindows() && exception.HResult == NoSpaceNumber);
}
