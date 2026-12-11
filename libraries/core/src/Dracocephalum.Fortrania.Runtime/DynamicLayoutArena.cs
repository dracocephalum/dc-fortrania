// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The native memory of a context that procedures take their working
/// buffers from where a call needs buffers of its own: a procedure that
/// may be running twice at once, one that calls itself or is come back to
/// by those it calls, cannot have the one place in the
/// <see cref="StaticLayoutArena"/> that others have. Each call takes a frame as
/// it is entered and lets go of it as it returns.
/// </summary>
/// <remarks>
/// <para>
/// It is a stack, as the thread's is, and not of one piece. Frames are
/// taken one after another from a block of the context's heap, and a
/// frame that does not fit what is left of the block begins the next,
/// which is taken from the heap then. A block never moves and no frame
/// lies in two, so an address into a frame is good until the frame is
/// let go of, and a procedure sees ordinary memory. Calls end in the
/// reverse of the order they began in, so letting go is setting the
/// arena back to where it stood: <see cref="GetMark"/> on the way in,
/// <see cref="Release"/> on the way out.
/// </para>
/// <para>
/// Blocks are powers of two, from <see cref="SmallestBlockBytes"/> to
/// <see cref="LargestBlockBytes"/>, each twice the one before. A frame
/// larger than the largest has a block of its own size. A block that no
/// frame is in any more is given back to the heap at once, but for one
/// kept above the block in use: without it, a loop whose calls cross
/// from one block into the next would take and give back a block at
/// every turn. When no frame is left the arena keeps its first block
/// and nothing else, and one that was never used holds nothing.
/// </para>
/// <para>
/// A frame is not cleared: what a procedure finds in a buffer it has not
/// stored to is what the language calls undefined. A context, and so its
/// arena, is used by one thread at a time.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class DynamicLayoutArena : IDisposable
{
    /// <summary>The bytes of the smallest block, which is the first unless a frame asks for more.</summary>
    public const int SmallestBlockBytes = 64 * 1024;

    /// <summary>The bytes of the largest block frames share; a frame larger than this has a block of its own.</summary>
    public const int LargestBlockBytes = 1024 * 1024;

    // Buffers hold numbers of every kind; a line of cache is the most any
    // of them, or a vector over them, asks for.
    private const int Alignment = 64;

    /// <summary>How many calls deep the frames of most procedures are kept room for while the arena is empty.</summary>
    public const int LevelsHeld = 4;

    private readonly FortranHeapContext _heap;

    // The blocks, the first at the bottom, each with its size.
    private readonly List<(nint Address, long Bytes)> _blocks = [];

    // How many procedures of the context's libraries take a frame of each
    // size, by the power of two that holds it.
    private readonly int[] _framesBySize = new int[64];

    // The block frames are being taken from: which it is, where it lies,
    // how large it is, and how much of it is taken.
    private int _current;
    private byte* _base;
    private long _limit;
    private long _top;
    private bool _isDisposed;

    // The size the first block is made at least, which is what the arena
    // keeps while no frame is taken.
    private long _heldWhenEmpty = SmallestBlockBytes;

    internal DynamicLayoutArena(FortranHeapContext heap) => _heap = heap;

    // Where the context keeps the buffers sized as a call begins.
    internal BufferPlacement Chosen { get; init; }

    /// <summary>
    /// Says whether a buffer whose size a call has just worked out is to
    /// be taken from the thread's stack and not as a frame, and counts it
    /// against what the call may still take. Any is, in a context that
    /// chose the stack for everything, and none in one that chose the
    /// arenas. Otherwise one that fits what is left is, and none is too
    /// small to count: how many a call takes is not known before it runs.
    /// </summary>
    /// <param name="bytes">The bytes of the buffer.</param>
    /// <param name="stackLeft">The bytes of the stack the call may still take for such buffers, which is less by the buffer's afterwards where it was counted.</param>
    /// <returns>Whether it is to be taken from the stack.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryTakeFromStack(long bytes, ref long stackLeft)
    {
        if (Chosen != BufferPlacement.Balanced)
        {
            return Chosen == BufferPlacement.Stack;
        }

        if (bytes > stackLeft)
        {
            return false;
        }

        stackLeft -= bytes;
        return true;
    }

    /// <summary>
    /// Gets a value indicating whether the context keeps every buffer
    /// sized as a call begins on the stack, so that a procedure which has
    /// nothing else to take a frame for takes none.
    /// </summary>
    public bool IsStackOnly => Chosen == BufferPlacement.Stack;

    /// <summary>Gets a value indicating whether no frame is taken: no procedure that takes one is running.</summary>
    public bool IsEmpty => _current == 0 && _top == 0;

    /// <summary>Gets the bytes of the blocks the arena holds, in use or kept.</summary>
    public long HeldBytes { get; private set; }

    /// <summary>Gets how many blocks the arena holds.</summary>
    public int BlockCount => _blocks.Count;

    /// <summary>
    /// Gets the bytes the arena keeps while no frame is taken, once one
    /// was: the size of its first block. It is what the libraries of the
    /// context said their calls need, a power of two from
    /// <see cref="SmallestBlockBytes"/> to <see cref="LargestBlockBytes"/>.
    /// </summary>
    public long HeldWhenEmptyBytes => _heldWhenEmpty;

    /// <summary>
    /// Takes note of the frames the procedures of a library take, each by
    /// its size, and works out again what the arena keeps while no frame
    /// is taken: what nine in ten of the frames of every library so far
    /// fit in, <see cref="LevelsHeld"/> calls deep, those larger than
    /// <see cref="LargestBlockBytes"/> left out. A procedure that asks
    /// for far more than the others then decides nothing, and is served
    /// when it is called.
    /// </summary>
    /// <param name="frameBytes">The bytes of the frame of each procedure of the library that takes one.</param>
    public void Declare(ReadOnlySpan<long> frameBytes)
    {
        foreach (var bytes in frameBytes)
        {
            _framesBySize[BitOperations.Log2(BitOperations.RoundUpToPowerOf2((ulong)Math.Max(bytes, 1)))]++;
        }

        // Those larger than blocks are have a block each when they are
        // called, and are set aside before the rest are counted: among a
        // few procedures, nine in ten would be all of them.
        var largest = BitOperations.Log2(LargestBlockBytes);
        var ordinary = 0;
        for (var size = 0; size <= largest; size++)
        {
            ordinary += _framesBySize[size];
        }

        if (ordinary == 0)
        {
            return;
        }

        // The smallest size that nine in ten of the rest are no larger
        // than.
        var wanted = ((ordinary * 9) + 9) / 10;
        var most = 0;
        for (var seen = _framesBySize[0]; seen < wanted; seen += _framesBySize[most])
        {
            most++;
        }

        Hold((1L << most) * LevelsHeld);
    }

    /// <summary>
    /// Raises what the arena keeps while no frame is taken, for a library
    /// whose calls need more than those before it. Nothing is taken or
    /// given back for it then: a first block smaller than this is given
    /// back when no frame is left in it, and the next is made this large.
    /// </summary>
    /// <param name="bytes">What the calls of a library are likely to need together; more than <see cref="LargestBlockBytes"/> is taken for that.</param>
    internal void Hold(long bytes) =>
        _heldWhenEmpty = Math.Max(_heldWhenEmpty, (long)BitOperations.RoundUpToPowerOf2((ulong)Math.Clamp(bytes, SmallestBlockBytes, LargestBlockBytes)));

    /// <summary>Says where the arena stands, for <see cref="Release"/> to set it back to.</summary>
    /// <returns>The mark.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public FrameMark GetMark() => new(_current, _top);

    /// <summary>Takes a frame.</summary>
    /// <param name="bytes">How many bytes the call needs.</param>
    /// <returns>The address of the frame, a multiple of 64, which is good until the arena is set back past it.</returns>
    /// <exception cref="ObjectDisposedException">The context has been disposed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte* Take(long bytes)
    {
        // What is left is compared with what is asked, and not the end of
        // the frame with the end of the block: a count too large to add
        // is then too large, and not a small number.
        var start = (_top + (Alignment - 1)) & -Alignment;
        if (bytes >= 0 && bytes <= _limit - start)
        {
            _top = start + bytes;
            return _base + start;
        }

        return TakeFromNextBlock(bytes);
    }

    /// <summary>Lets go of every frame taken since a mark, and gives back to the heap the blocks nothing is in any more, but for one.</summary>
    /// <param name="mark">Where the arena stood, as <see cref="GetMark"/> said.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Release(FrameMark mark)
    {
        // Back to where no frame is left, the blocks kept are looked at
        // too, which is no part of a call that returns into another.
        if (mark.Block == _current && mark.Top != 0)
        {
            _top = mark.Top;
            return;
        }

        ReleaseBlocks(mark);
    }

    /// <summary>Lets go of every frame, as a call that found the arena empty does however it ends.</summary>
    public void Clear() => Release(default);

    /// <summary>Gives every block back. No address into the arena may be used afterwards.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        FreeFrom(0);
        Enter(0, 0);
    }

    private byte* TakeFromNextBlock(long bytes)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);

        // The block kept above the one in use serves if the frame fits it.
        // A first block no frame is in is the same case: nothing was taken
        // of it, and what does not fit it replaces it.
        var next = _blocks.Count == 0 || (_current == 0 && _top == 0) ? 0 : _current + 1;
        if (next < _blocks.Count && _blocks[next].Bytes < bytes)
        {
            FreeFrom(next);
        }

        if (next == _blocks.Count)
        {
            var size = ChooseBlockBytes(bytes, next == 0 ? _heldWhenEmpty / 2 : _blocks[next - 1].Bytes);
            _blocks.Add(((nint)_heap.AllocateBlock(FortranHeapUsage.CallFrames, size, Alignment, zeroed: false), size));
            HeldBytes += size;
        }

        Enter(next, bytes);
        return _base;
    }

    // A block for a frame: of the frame's own size where that is more than
    // blocks are, and otherwise a power of two that holds it, twice the
    // block before at least and the largest at most.
    private static long ChooseBlockBytes(long bytes, long before)
    {
        if (bytes > LargestBlockBytes)
        {
            return (bytes + (Alignment - 1)) & -Alignment;
        }

        var doubled = Math.Min(Math.Max(before * 2, SmallestBlockBytes), LargestBlockBytes);
        return Math.Max(doubled, (long)BitOperations.RoundUpToPowerOf2((ulong)Math.Max(bytes, 1)));
    }

    private void ReleaseBlocks(FrameMark mark)
    {
        // One block is kept above the one gone back to, while a frame is
        // left; with none left the first block alone is kept, and not
        // even that where it was made for one frame larger than blocks
        // are, or is smaller than what is to be kept now, so that the
        // next is made that large.
        var isEmpty = mark.Block == 0 && mark.Top == 0;
        var kept = isEmpty ? 1 : mark.Block + 2;
        if (isEmpty && _blocks.Count > 0 && (_blocks[0].Bytes > LargestBlockBytes || _blocks[0].Bytes < _heldWhenEmpty))
        {
            kept = 0;
        }

        FreeFrom(kept);
        Enter(mark.Block, mark.Top);
    }

    private void FreeFrom(int first)
    {
        for (var index = _blocks.Count - 1; index >= first; index--)
        {
            HeldBytes -= _blocks[index].Bytes;
            _heap.FreeBlock((byte*)_blocks[index].Address);
            _blocks.RemoveAt(index);
        }
    }

    private void Enter(int block, long top)
    {
        _current = block;
        _top = top;
        if (block < _blocks.Count)
        {
            _base = (byte*)_blocks[block].Address;
            _limit = _blocks[block].Bytes;
        }
        else
        {
            _base = null;
            _limit = 0;
        }
    }
}
