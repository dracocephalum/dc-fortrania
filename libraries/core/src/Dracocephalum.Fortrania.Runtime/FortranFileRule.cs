// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.Collections.Generic;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// How some files are treated, one of the rules of a
/// <see cref="FortranIO"/>: which files it takes, by what a request for
/// one says, and which provider gives them and how they are read, what a
/// program may do to them and how long they are kept.
/// </summary>
/// <remarks>
/// <para>
/// Every property that says which files is left out or has to hold, so a
/// rule that says none takes every file. What cannot be written down is a
/// condition given in code under a name, which <see cref="Condition"/>
/// names. An <c>INQUIRE</c> by file says no status, access method, form or
/// unit, so a rule that asks for one does not take it.
/// </para>
/// <para>
/// Every property that says how is left out or says it, and one left out
/// is as the <see cref="FortranIOOptions"/> say. A rule never takes the
/// units a program starts with, which are the console's.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed record FortranFileRule
{
    /// <summary>
    /// Gets the pattern of the file's name: <c>*</c> stands for any
    /// characters within a folder's name, <c>**</c> for any number of
    /// folders, and <c>?</c> for one character; <c>/</c> and <c>\</c> are
    /// one. A pattern from the root is matched against the name made full,
    /// and any other against the name as the program gave it.
    /// </summary>
    /// <remarks>
    /// Case counts or not as it does to the file system of the machine:
    /// not on Windows and macOS, and elsewhere it does.
    /// </remarks>
    public string? Path { get; init; }

    /// <summary>Gets the status an <c>OPEN</c> has to say.</summary>
    public FortranFileStatus? Status { get; init; }

    /// <summary>Gets the name of the program unit the statement has to be in, without regard to case.</summary>
    public string? ProgramUnit { get; init; }

    /// <summary>Gets the number of the unit the statement has to name.</summary>
    public int? Unit { get; init; }

    /// <summary>Gets whether the file has to be one no <c>OPEN</c> asked for, <see cref="FortranFileRequest.IsImplicit"/>, or one that an <c>OPEN</c> did.</summary>
    public bool? IsImplicit { get; init; }

    /// <summary>Gets how the unit's records have to be reached, as an <c>OPEN</c> says with <c>ACCESS=</c>.</summary>
    public FortranFileAccessMethod? AccessMethod { get; init; }

    /// <summary>Gets whether the unit's records have to be text or bytes.</summary>
    public FortranFileForm? Form { get; init; }

    /// <summary>
    /// Gets the tags of the contexts the rule takes, of which a context's
    /// <see cref="FortranContextOptions.Tag"/> has to be one; every context,
    /// tagged or not, where left out.
    /// </summary>
    public IReadOnlyList<string>? Tags { get; init; }

    /// <summary>Gets the name of a condition given to the <see cref="FortranIO"/>, which the request has to meet.</summary>
    public string? Condition { get; init; }

    /// <summary>Gets the name of the provider that gives the files; the default provider where left out.</summary>
    public string? Provider { get; init; }

    /// <summary>Gets what a file has in memory while a program reads it.</summary>
    public FortranFileMemoryMode? MemoryMode { get; init; }

    /// <summary>Gets what a program may do to a file.</summary>
    public FortranFileAccess? Access { get; init; }

    /// <summary>Gets how long what is held of a file in memory is kept.</summary>
    public FortranFileMemoryRetention? MemoryRetention { get; init; }

    /// <summary>Gets who else may have a file while a unit has it.</summary>
    public FortranFileShare? Share { get; init; }

    /// <summary>Gets the bytes of the buffer a file read from the disk with nothing held in memory is given; zero for none.</summary>
    public int? BufferSize { get; init; }

    /// <summary>
    /// Gets the order a file holds the bytes of its numbers in, which comes
    /// before what an <c>OPEN</c> or the context says. Where left out it is
    /// theirs: the options' <see cref="FortranIOOptions.ByteOrder"/> is
    /// the last that is asked, not one that comes before them.
    /// </summary>
    public FortranByteOrder? ByteOrder { get; init; }
}
