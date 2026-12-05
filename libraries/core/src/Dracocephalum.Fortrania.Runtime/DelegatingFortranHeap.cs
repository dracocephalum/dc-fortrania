// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A heap that hands everything on to another, for one to be derived from
/// that does something before or after: counts what is taken, keeps
/// blocks to hand out again, refuses past a limit. What it does not
/// override is the other heap's doing.
/// </summary>
/// <remarks>
/// <para>
/// Taking a block and giving one back are for a heap to do and not for
/// its callers, who take a <see cref="FortranHeapBlock"/> and dispose it;
/// so a heap cannot ask those of another heap as a caller would. This is
/// how one heap is put around another all the same.
/// </para>
/// <para>
/// A block made longer is not handed on: it is taken, copied and given
/// back by this heap's own two calls, so that one deriving from this sees
/// every block that comes and goes by overriding those two and no third.
/// One that would have the other heap make a block longer where it lies
/// overrides <see cref="FortranHeap.Reallocate"/> to say so.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract unsafe class DelegatingFortranHeap : FortranHeap
{
    /// <summary>Initializes a new instance of the <see cref="DelegatingFortranHeap"/> class.</summary>
    /// <param name="inner">The heap everything is handed on to; the system's own is <see cref="FortranHeap.Native"/>.</param>
    protected DelegatingFortranHeap(FortranHeap inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        Inner = inner;
    }

    /// <summary>Gets the heap everything is handed on to.</summary>
    public FortranHeap Inner { get; }

    /// <inheritdoc/>
    public override bool IsManaged => Inner.IsManaged;

    /// <inheritdoc/>
    protected internal override void* Allocate(FortranHeapUsage usage, nuint bytes, nuint alignment, bool zeroed) => Inner.Allocate(usage, bytes, alignment, zeroed);

    /// <inheritdoc/>
    protected internal override void Free(FortranHeapUsage usage, void* block, nuint bytes) => Inner.Free(usage, block, bytes);
}
