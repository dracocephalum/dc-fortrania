// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Runtime.CompilerServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A common block of a program: storage that every program unit naming
/// the block shares, each laying it out with its own variables. A library
/// declares the blocks its units name, with the bytes they take of each,
/// when it is made; the storage is taken the first time a procedure uses
/// the block, as large as the most any library had declared by then, and
/// it is zero. From then on it never moves and never grows.
/// </summary>
/// <remarks>
/// Like the rest of what a context holds for its program, a block serves
/// one caller at a time and takes no lock.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class FortranCommonBlock
{
    // What a block's address is a multiple of, which serves any numeric
    // type.
    private const int Alignment = 16;

    private readonly FortranHeapContext _heap;
    private byte* _address;
    private string _largestDeclarer = string.Empty;

    internal FortranCommonBlock(FortranHeapContext heap, string scope, string name)
    {
        _heap = heap;
        Scope = scope;
        Name = name;
    }

    /// <summary>Gets what the block's name is known within: the project whose libraries share it.</summary>
    public string Scope { get; }

    /// <summary>Gets the block's name, in upper case; empty for blank common.</summary>
    public string Name { get; }

    /// <summary>Gets the bytes of the block: the most any library has declared, which is what it has once its storage is taken.</summary>
    public long Size { get; private set; }

    /// <summary>Gets the address of the block's first byte, or null while no procedure has used the block.</summary>
    public byte* Address => _address;

    /// <summary>Takes the block's storage where it has none yet. Its bytes are zero.</summary>
    /// <returns>The address of the block's first byte, which never changes.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public byte* Allocate()
    {
        if (_address == null)
        {
            _address = _heap.Allocate(FortranHeapUsage.CommonBlocks, Size, Alignment);
        }

        return _address;
    }

    // A library says how many bytes its units take of the block. One that
    // takes no more than the block has joins it, before its storage is
    // taken or after; one that takes more makes the block larger while it
    // has no storage, and is refused once it has.
    internal void Declare(long size, string library)
    {
        if (size <= Size)
        {
            return;
        }

        if (_address != null)
        {
            var block = Name.Length == 0 ? "Blank common" : $"The common block {Name}";
            throw new InvalidOperationException(
                $"{block} of {Scope} has its storage, {Size} bytes as {_largestDeclarer} declares it, and the library {library} declares it with {size}. "
                + "Storage that is in use cannot grow: make the library before any procedure that uses the block runs.");
        }

        Size = size;
        _largestDeclarer = library;
    }
}
