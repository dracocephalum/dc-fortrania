// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// How one file is treated, as the <see cref="FortranIO"/> worked it out
/// from its rules and options when the file was asked for, and handed to
/// the provider in the request.
/// </summary>
/// <param name="MemoryMode">What the file has in memory while it is read.</param>
/// <param name="Access">What a program may do to it.</param>
/// <param name="MemoryRetention">How long what is held of it in memory is kept.</param>
/// <param name="BufferSize">The bytes of its buffer where it is read from the disk with nothing held; zero for none.</param>
/// <param name="ByteOrder">The order it holds the bytes of its numbers in; the default leaves it to the <c>OPEN</c> and the context.</param>
/// <param name="Share">Who else may have it while a unit has it.</param>
/// <param name="RuleIndex">The place among the rules of the one that took it, from none; less than none where none did and the options say.</param>
internal readonly record struct FortranFileTreatment(
    FortranFileMemoryMode MemoryMode,
    FortranFileAccess Access,
    FortranFileMemoryRetention MemoryRetention,
    int BufferSize,
    FortranByteOrder ByteOrder,
    FortranFileShare Share = FortranFileShare.ReadWrite,
    int RuleIndex = -1);
