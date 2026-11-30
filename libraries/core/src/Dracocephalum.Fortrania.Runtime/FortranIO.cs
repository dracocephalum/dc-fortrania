// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a file name stands for, to every context it is given to: the
/// providers a statement that names a file is answered by. A host sets one
/// up once and may give it to any number of contexts, which then find the
/// same files under the same names; a context given none makes one of its
/// own, for files on disk.
/// </summary>
/// <remarks>
/// <para>
/// It is the shared half of a program's input and output. The other half,
/// <see cref="FortranIOContext"/>, is one context's: its units, and the
/// streams and bytes its host registered under a name, which are asked
/// before any provider here.
/// </para>
/// <para>
/// It may be used and changed from several threads at once. What the
/// contexts given one may do at once to the files they share through it
/// is one boundary for every provider, which the design has under <i>What
/// several threads may do at once is one boundary</i>: nothing is unsafe,
/// a read is exact while nobody writes that file, and keeping two
/// contexts from writing the same bytes is the host's.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranIO
{
    /// <summary>Initializes a new instance of the <see cref="FortranIO"/> class, for files on disk.</summary>
    public FortranIO()
        : this(new DiskFileProvider())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranIO"/> class.</summary>
    /// <param name="providers">The providers, in the order they are asked. With none, no file can be opened until one is added.</param>
    public FortranIO(params IFortranFileProvider[] providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        foreach (var provider in providers)
        {
            ArgumentNullException.ThrowIfNull(provider, nameof(providers));
        }

        Providers = new FortranFileProviderCollection([.. providers]);
    }

    /// <summary>Gets the providers, in the order they are asked.</summary>
    public FortranFileProviderCollection Providers { get; }

    /// <summary>
    /// Gets the order unformatted files hold the bytes of their numbers
    /// in, for every context given this that says none of its own, where
    /// neither a file nor its <c>OPEN</c> says one;
    /// <see cref="FortranByteOrder.Default"/>, which it is unless set, is
    /// the order of the machine.
    /// </summary>
    public FortranByteOrder ByteOrder { get; init; }
}
