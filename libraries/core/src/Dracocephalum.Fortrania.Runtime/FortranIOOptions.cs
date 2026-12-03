// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.Collections.Generic;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a <see cref="FortranIO"/> is told when it is made: which provider
/// takes a file no rule gives to another, how files are treated, and the
/// rules that say otherwise for some of them. It holds nothing but text,
/// numbers and names of values, so that it binds from a host's settings as
/// they stand.
/// </summary>
/// <remarks>
/// <para>
/// A file is treated as the first rule that takes it says, and where that
/// rule says nothing of a setting, or no rule takes the file, as these
/// properties say.
/// </para>
/// <para>
/// It is read once, when the <see cref="FortranIO"/> is made, and what is
/// changed in it afterwards changes nothing.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranIOOptions
{
    /// <summary>
    /// Gets or sets the name of the provider that takes every file no rule
    /// gives to another. Left <see langword="null"/>, there is none, unless
    /// the <see cref="FortranIO"/> is given no providers and makes its own
    /// of the disk's files, which is then the default.
    /// </summary>
    /// <remarks>
    /// Without one, a file no rule takes has no provider: a context's own
    /// <see cref="FortranIO"/>, <see cref="FortranIOContext.Local"/>, leaves
    /// it to the shared one, and an <c>OPEN</c> of it through the shared one
    /// fails. Every rule then names its provider.
    /// </remarks>
    public string? DefaultProvider { get; set; }

    /// <summary>
    /// Gets or sets the name of the provider that gives the units a
    /// program starts with, the screen and the keyboard, which no rule
    /// takes; the one named <c>ConsoleFileProvider</c>, when left
    /// <see langword="null"/>, and none where there is no such one, so that
    /// a program's output goes nowhere unless its context is given a
    /// writer.
    /// </summary>
    public string? ConsoleProvider { get; set; }

    /// <summary>
    /// Gets or sets what a file has in memory while a program reads it:
    /// nothing, which it is unless set, a snapshot of the whole file, or
    /// the file mapped. Only a provider of a disk's files holds a file so,
    /// for now.
    /// </summary>
    public FortranFileMemoryMode MemoryMode { get; set; }

    /// <summary>
    /// Gets or sets what a program may do to a file: read and write it,
    /// which it may unless set, only read it, or read and write it with
    /// nothing reaching where the file is.
    /// </summary>
    public FortranFileAccess Access { get; set; }

    /// <summary>
    /// Gets or sets how long what is held of a file in memory is kept:
    /// until the last unit connected to it is closed, which it is unless
    /// set, or until the provider is told to let go.
    /// </summary>
    public FortranFileMemoryRetention MemoryRetention { get; set; }

    /// <summary>
    /// Gets or sets who else may have a file while a unit has it: anyone,
    /// which may unless set, only those who read it, or nobody.
    /// </summary>
    public FortranFileShare Share { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a read of a file sees each
    /// write to that file whole, of whichever context, and two writes to it
    /// come one after the other. It is not unless set, and then costs
    /// nothing; set, a write takes the file's lock and a read is made again
    /// where a write overlapped it.
    /// </summary>
    /// <remarks>
    /// It is said of one file, through this <see cref="FortranIO"/>: two
    /// files are not ordered with each other, and another program, or
    /// another <see cref="FortranIO"/>, that writes the file is the
    /// system's to order. Nothing several threads do is unsafe without it.
    /// </remarks>
    public bool IsSynchronized { get; set; }

    /// <summary>
    /// Gets or sets the bytes of the buffer a file read from the disk with
    /// nothing held in memory is given; zero, which it is unless set, for
    /// none.
    /// </summary>
    public int BufferSize { get; set; }

    /// <summary>
    /// Gets or sets the order unformatted files hold the bytes of their
    /// numbers in, for every context that says none of its own, where
    /// neither a file, a rule nor an <c>OPEN</c> says one;
    /// <see cref="FortranByteOrder.Default"/>, which it is unless set, is
    /// the order of the machine.
    /// </summary>
    public FortranByteOrder ByteOrder { get; set; }

    /// <summary>
    /// Gets or sets the rules, in the order they are asked: a file is
    /// treated as the first that takes it says.
    /// </summary>
    public IReadOnlyList<FortranFileRule> Rules { get; set; } = [];
}
