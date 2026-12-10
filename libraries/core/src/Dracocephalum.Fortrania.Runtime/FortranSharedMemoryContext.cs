// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The storage of one context that is shared by name: the common blocks
/// of its program. It says which block a name stands for to a library, and
/// holds the blocks. A context has one, and its libraries declare their
/// blocks to it when they are made.
/// </summary>
/// <remarks>
/// A block's name is known within a scope, the project that declares it:
/// libraries of one project share the block of a name, and two projects
/// that happen to use one name each have their own.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranSharedMemoryContext
{
    private readonly FortranHeapContext _heap;
    private readonly Dictionary<(string Scope, string Name), FortranCommonBlock> _commonBlocks = [];

    internal FortranSharedMemoryContext(FortranHeapContext heap) => _heap = heap;

    /// <summary>Gives the common block a name stands for within a scope, made on the first asking, having noted the bytes a library takes of it.</summary>
    /// <param name="scope">What the name is known within: the project of the library.</param>
    /// <param name="name">The block's name, in upper case; empty for blank common.</param>
    /// <param name="size">The bytes the library's units take of the block, the most any of them does.</param>
    /// <param name="library">The library's name, for a message.</param>
    /// <returns>The block, which every library of the scope is given for the name.</returns>
    /// <exception cref="InvalidOperationException">The block has its storage already, and that is smaller than <paramref name="size"/>.</exception>
    public FortranCommonBlock DeclareCommonBlock(string scope, string name, long size, string library)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentOutOfRangeException.ThrowIfNegative(size);

        if (!_commonBlocks.TryGetValue((scope, name), out var block))
        {
            block = new FortranCommonBlock(_heap, scope, name);
            _commonBlocks.Add((scope, name), block);
        }

        block.Declare(size, library);
        return block;
    }
}
