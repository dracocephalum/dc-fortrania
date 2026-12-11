// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The native memory the procedures of a program keep their working
/// buffers in when those are not on the stack. Each translated project has
/// a region of it, where each of its procedures has a fixed place; the
/// arena lays the regions out, one after another in the order the projects
/// can call each other, and holds the memory they lie in.
/// </summary>
/// <remarks>
/// <para>
/// A procedure's place is fixed when it is translated, from the calls by
/// name within its project. Nothing is taken or given back when a
/// procedure is called, and nothing has to be undone after an exception.
/// </para>
/// <para>
/// The arena is used in copies, one open on top of another, all laid out
/// alike. The outermost call into translated code opens the first with
/// <see cref="Push"/> and closes it with <see cref="Pop"/> however it ends;
/// a call through a procedure argument, which may call back into a library
/// whose chain is still running, opens one more for itself. A procedure
/// takes its buffers from the copy open when it is entered, and keeps them
/// there until it returns.
/// </para>
/// <para>
/// What is too large for the stack lies in the arena unless the context
/// chose the stack for everything. A project that keeps its buffers on the stack and has
/// such a buffer has its region all the same, and since nothing opens a
/// copy for it, a copy is there for it while none is open: the outermost
/// call uses that one, and a call through a procedure argument the one it
/// opens.
/// </para>
/// <para>
/// A library that needs more than the arena has, or that moves a region,
/// changes the layout while procedures may be running in it. Their memory
/// is never taken from under them: each copy in use is replaced by one laid
/// out anew, made as soon as its depth is open, and the old one is kept
/// until the copy it was is closed, when every procedure that can be using
/// it has returned.
/// </para>
/// <para>A context, and so its arena, is used by one thread at a time.</para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe class StaticLayoutArena : IDisposable
{
    // Buffers hold numbers of every kind; a line of cache is the most any
    // of them, or a vector over them, asks for.
    private const int Alignment = 64;

    private readonly FortranHeapContext _heap;
    private readonly DynamicLayoutArena _frames;
    private readonly LocalBufferPlacement _chosen;

    // Where the arena of frames stood as each copy was opened, by the
    // depth of the copy, which closing the copy sets it back to: so a call
    // that ends by a throw lets go of the frames taken beneath it.
    private readonly List<FrameMark> _marks = [];
    private readonly int _depthLimit;
    private readonly List<StaticLayoutRegion> _regions = [];

    // The copy made for each depth reached so far, by the depth: zero
    // where none is made yet, or where the one there was replaced. The
    // one for no depth at all, the first, is made only for a project on
    // the stack that has buffers too large for it.
    private readonly List<nint> _copies = [];

    // Copies replaced while procedures may still be using them, each with
    // the depth whose close frees it.
    private readonly List<(nint Copy, int Depth)> _retired = [];

    // The regions that have a place in the copies, which are those told
    // where they start whenever a copy opens or closes; and whether one
    // of them is on the stack, so that a copy is in use while none is
    // open. Both are worked out when a library is made, and only read on
    // a call.
    private StaticLayoutRegion[] _placed = [];
    private bool _usesCopyAtNoDepth;

    private long _bytes;
    private int _depth;
    private bool _isDisposed;

    internal StaticLayoutArena(FortranHeapContext heap, DynamicLayoutArena frames, LocalBufferPlacement chosen, int callbackDepth)
    {
        _heap = heap;
        _frames = frames;
        _chosen = chosen;

        // The outermost call opens a copy, and each call through a procedure
        // argument running inside it one more.
        _depthLimit = callbackDepth + 1;
    }

    /// <summary>Gets how many bytes each copy of the arena has; zero while no project keeps its buffers in it.</summary>
    public long Bytes => _bytes;

    /// <summary>
    /// Gets how many copies of the arena are open: none while nothing
    /// translated runs, one during a call from outside, and one more for
    /// each call through a procedure argument running inside it.
    /// </summary>
    public int Depth => _depth;

    // How many replaced copies are kept for procedures that may still be
    // using them.
    internal int RetiredCount => _retired.Count;

    /// <summary>
    /// Gives the region of a project, laying the regions out again when the
    /// project is new to the context or asks for more than it had. Every
    /// library of a project asks when it is made, and all of them are given
    /// the same region, as large as the most any of them asked for:
    /// libraries of a project that never call each other need no more
    /// together than the larger, and one never made takes nothing.
    /// </summary>
    /// <remarks>
    /// A library asks for all that the libraries it calls into within its
    /// project need, and a project that calls into another for all that one
    /// can need; so a library made on its first call, while its caller runs,
    /// finds the arena as large as it needs already. One that does not, made
    /// by code the translation does not see, is given a new copy, and the
    /// procedures running keep theirs.
    /// </remarks>
    /// <param name="project">The project's name, which is what tells projects apart.</param>
    /// <param name="ownBytes">What the library needs of the project's own region: its procedures' and those of the libraries of the project they call.</param>
    /// <param name="reachBytes">What a call into the library can need: what it needs of its region and the deepest chain of the projects it calls into.</param>
    /// <param name="refersTo">The names of the projects it calls into.</param>
    /// <param name="translatedFor">
    /// What the project was translated for: <see cref="LocalBufferPlacement.Balanced"/>
    /// when its procedures choose on entry, and otherwise the one place they
    /// know.
    /// </param>
    /// <param name="hasLargeBuffers">Whether a procedure of the project has a buffer too large for the stack, which lies in the region whatever is chosen for the others.</param>
    /// <returns>The region.</returns>
    /// <exception cref="InvalidOperationException">The context asks for one place and the project was translated for the other.</exception>
    public StaticLayoutRegion Register(string project, long ownBytes, long reachBytes, ReadOnlySpan<string> refersTo, LocalBufferPlacement translatedFor, bool hasLargeBuffers)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentOutOfRangeException.ThrowIfNegative(ownBytes);
        ArgumentOutOfRangeException.ThrowIfLessThan(reachBytes, ownBytes);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        StaticLayoutRegion? region = null;
        foreach (var known in _regions)
        {
            if (known.Project == project)
            {
                region = known;
                break;
            }
        }

        if (region is not null && ownBytes <= region.OwnBytes && reachBytes <= region.ReachBytes && (region.HasLargeBuffers || !hasLargeBuffers))
        {
            return region;
        }

        var isNew = region is null;
        if (region is null)
        {
            if (_chosen != LocalBufferPlacement.Balanced && translatedFor != LocalBufferPlacement.Balanced && _chosen != translatedFor)
            {
                throw new InvalidOperationException(
                    $"The context keeps local buffers in the {Name(_chosen)}, and {project} was translated for the {Name(translatedFor)} alone.");
            }

            // The context's choice where it made one, else the project's,
            // and the stack where neither did.
            var place = _chosen != LocalBufferPlacement.Balanced ? _chosen : translatedFor;
            region = new StaticLayoutRegion(project, ownBytes, reachBytes, refersTo.ToArray(), place, hasLargeBuffers);
            _regions.Add(region);
        }

        var (own, reach, large) = (region.OwnBytes, region.ReachBytes, region.HasLargeBuffers);
        region.OwnBytes = Math.Max(own, ownBytes);
        region.ReachBytes = Math.Max(reach, reachBytes);
        region.HasLargeBuffers = large || hasLargeBuffers;
        try
        {
            FindPlaced();
            LayOut();
        }
        catch
        {
            // Nothing of the arena changed but what the library asked for,
            // which it is left without.
            if (isNew)
            {
                _regions.Remove(region);
            }
            else
            {
                (region.OwnBytes, region.ReachBytes, region.HasLargeBuffers) = (own, reach, large);
            }

            FindPlaced();
            throw;
        }

        return region;
    }

    /// <summary>
    /// Opens a copy of the arena on top of those open, for a call that may
    /// reach libraries whose procedures are running in the copy below: the
    /// outermost call into translated code, or a call through a procedure
    /// argument. <see cref="Pop"/> closes it, and is to be called however
    /// the call ends.
    /// </summary>
    /// <exception cref="FortranCallbackDepthException">More calls through a procedure argument are running, one inside another, than the context allows.</exception>
    public void Push()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_depth >= _depthLimit)
        {
            throw new FortranCallbackDepthException(_depthLimit - 1);
        }

        // Made before anything changes, so that a failure leaves the arena
        // as it was.
        MakeCopy(_depth + 1);
        _marks.Add(_frames.GetMark());
        _depth++;
        Point();
    }

    /// <summary>Closes the copy of the arena <see cref="Push"/> opened last, and goes back to the one below.</summary>
    /// <exception cref="InvalidOperationException">No copy is open.</exception>
    public void Pop()
    {
        if (_depth == 0)
        {
            throw new InvalidOperationException("No copy of the arena is open to close.");
        }

        // Every procedure entered while this copy was open has returned, so
        // what was replaced at this depth is used by nothing.
        for (var index = _retired.Count - 1; index >= 0; index--)
        {
            if (_retired[index].Depth == _depth)
            {
                Free(_retired[index].Copy);
                _retired.RemoveAt(index);
            }
        }

        _depth--;
        Point();

        // The frames taken while the copy was open are let go of with it,
        // whether the calls that took them returned or a throw ended them.
        _frames.Release(_marks[_depth]);
        _marks.RemoveAt(_depth);
    }

    /// <summary>
    /// Ends the arena. Its copies are the context's heap's, and are freed
    /// when the context is disposed. No address into them may be used
    /// after that.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        _copies.Clear();
        _retired.Clear();
        _bytes = 0;
    }

    private static string Name(LocalBufferPlacement place) => place == LocalBufferPlacement.Arena ? "arena" : "stack";

    // A copy is a block of the context's heap by itself: it is large, and
    // one that was replaced is given back before the context ends. What
    // it holds is written before it is read, so it need not be zero.
    private nint Allocate(long bytes) => (nint)_heap.AllocateBlock(FortranHeapUsage.LocalBuffers, bytes, Alignment, zeroed: false);

    private void Free(nint copy) => _heap.FreeBlock((byte*)copy);

    // A region starts after those of every project that can call into its
    // own, so that a chain from one project into the next goes on where the
    // first left off. A copy is as large as the deepest such chain can
    // reach, the projects not yet made among them. Where that is more than
    // a copy has, or a region moves, every copy is replaced: the one open
    // now at once, and one deeper down when its depth is open again. The new
    // copy is made before anything changes, so that a failure leaves the
    // arena as it was.
    private void LayOut()
    {
        var bases = new long[_regions.Count];
        Array.Fill(bases, -1);
        long needed = 0;
        var moves = false;
        for (var index = 0; index < _regions.Count; index++)
        {
            var region = _regions[index];
            if (region.IsInArena)
            {
                var start = GetBase(index, bases);
                needed = Math.Max(needed, start + region.ReachBytes);
                moves |= region.Base >= 0 && region.Base != start;
            }
        }

        if (needed > _bytes || moves)
        {
            var bytes = Math.Max(needed, _bytes);
            var fresh = IsCopyInUse ? Allocate(bytes) : 0;
            for (var index = 0; index < _copies.Count; index++)
            {
                // A copy of a depth open, or of none, may hold the buffers
                // of procedures running; one deeper than that holds
                // nothing. The copy of no depth has no close to free it
                // at, and goes back with the context.
                if (_copies[index] != 0)
                {
                    if (index <= _depth)
                    {
                        _retired.Add((_copies[index], index));
                    }
                    else
                    {
                        Free(_copies[index]);
                    }

                    _copies[index] = 0;
                }
            }

            _bytes = bytes;
            if (fresh != 0)
            {
                while (_copies.Count <= _depth)
                {
                    _copies.Add(0);
                }

                _copies[_depth] = fresh;
            }
        }

        for (var index = 0; index < _regions.Count; index++)
        {
            _regions[index].Base = bases[index];
        }

        Point();
    }

    // Projects do not call each other both ways, so this ends.
    private long GetBase(int index, long[] bases)
    {
        if (bases[index] >= 0)
        {
            return bases[index];
        }

        var project = _regions[index].Project;
        long start = 0;
        for (var caller = 0; caller < _regions.Count; caller++)
        {
            if (_regions[caller].IsInArena && Array.IndexOf(_regions[caller].RefersTo, project) >= 0)
            {
                start = Math.Max(start, GetBase(caller, bases) + _regions[caller].OwnBytes);
            }
        }

        bases[index] = start;
        return start;
    }

    // Whether procedures take buffers from a copy at the depth open now:
    // at any depth but none, and at none where a project on the stack has
    // buffers too large for it.
    private bool IsCopyInUse => _depth > 0 || _usesCopyAtNoDepth;

    // Which regions have a place in the copies, after a library was made
    // or could not be.
    private void FindPlaced()
    {
        var placed = new List<StaticLayoutRegion>();
        var usesCopyAtNoDepth = false;
        foreach (var region in _regions)
        {
            if (region.IsInArena)
            {
                placed.Add(region);
                usesCopyAtNoDepth |= region.IsOnStack;
            }
        }

        _placed = [.. placed];
        _usesCopyAtNoDepth = usesCopyAtNoDepth;
    }

    // The copy a depth uses, made where there is none: the first time the
    // depth is reached, or the first time it is open again after its copy
    // was replaced. A depth that has its copy, which is every call but the
    // first to reach it, is told so by one test.
    private void MakeCopy(int index)
    {
        if (_bytes == 0 || (index < _copies.Count && _copies[index] != 0))
        {
            return;
        }

        while (_copies.Count <= index)
        {
            _copies.Add(0);
        }

        _copies[index] = Allocate(_bytes);
    }

    // Each region of the arena told where its procedures take their
    // buffers now: from the copy open, or through a call that opens one
    // when none is; and one on the stack with buffers too large for it,
    // where those lie. Where the copy cannot be made, the stack: a
    // procedure reached from one running tests for nothing else, and the
    // stack is memory that is there.
    private void Point()
    {
        byte* copy = null;
        if (_bytes > 0 && IsCopyInUse)
        {
            // Made already but for the first call to reach the depth, so
            // that what may fail is kept out of every other.
            var made = _depth < _copies.Count ? _copies[_depth] : 0;
            copy = (byte*)(made != 0 ? made : MakeCopyOrPointAtStack());
        }

        // A region whose buffers are all in the arena is told that a copy
        // is open or that none is; one on the stack only where what is
        // too large for it lies. A base added to no copy is never read:
        // there is a copy wherever a region has bytes.
        var source = _depth > 0 ? BufferSource.Arena : BufferSource.None;
        var placed = _placed;
        for (var index = 0; index < placed.Length; index++)
        {
            var region = placed[index];
            if (region.IsOnStack)
            {
                region.Start = copy + region.Base;
            }
            else
            {
                region.CurrentSource = source;
                region.Start = source == BufferSource.Arena ? copy + region.Base : null;
            }
        }
    }

    private nint MakeCopyOrPointAtStack()
    {
        try
        {
            MakeCopy(_depth);
        }
        catch
        {
            foreach (var region in _placed)
            {
                region.CurrentSource = BufferSource.Stack;
                region.Start = null;
            }

            throw;
        }

        return _copies[_depth];
    }
}
