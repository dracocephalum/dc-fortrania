// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// What a <see cref="FortranIO"/> that is synchronized puts around a unit's
/// file, <see cref="FortranIOOptions.IsSynchronized"/>: a read that sees
/// each write of that file whole, of whichever context, and writes that
/// come one after another.
/// </content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed partial class FortranIO
{
    // One file's sequence, beside its count of units, which every unit on
    // the file has: a lock that its writes are made under, and a number
    // that is odd while one is under way and changes with each. A read
    // takes no lock: it takes the number, reads, and reads again where the
    // number was odd or is another by then.
    //
    // It guards what a file holds and nothing of where it lies. That every
    // byte a read reaches is still the file's, while another unit makes the
    // file longer or moves it, each kind of file sees to with no sequence;
    // the sequence only has a read that overlapped a write read again.
    internal sealed class FileSequence
    {
        // Whether the processor keeps loads in order with loads, and stores
        // with stores, as x86 and x64 do: there a sequence needs only that
        // the compiler keep them so, which Volatile does, and a fence costs
        // a read some 15 ns. Elsewhere, Arm among them, it takes fences.
        // Read once, so that the compiler leaves only one of the two ways.
        private static readonly bool IsOrdered = RuntimeInformation.ProcessArchitecture is Architecture.X86 or Architecture.X64;

        private readonly Lock _gate = new();
        private int _number;

        public Lock Gate => _gate;

        // The number to read under, once no write is under way.
        public int BeginRead()
        {
            var number = Volatile.Read(ref _number);
            if ((number & 1) == 0)
            {
                return number;
            }

            var spin = default(SpinWait);
            do
            {
                spin.SpinOnce();
                number = Volatile.Read(ref _number);
            }
            while ((number & 1) != 0);

            return number;
        }

        // Whether nothing was written since the number was taken. Where
        // the processor reorders loads, the fence keeps the bytes read from
        // being read after the number is, which an acquire alone does not.
        public bool IsUnchanged(int number)
        {
            if (!IsOrdered)
            {
                Interlocked.MemoryBarrier();
            }

            return Volatile.Read(ref _number) == number;
        }

        // Called under the gate, around a write, so that only one writer
        // changes the number at a time. The number is odd before the first
        // byte is written, which a fence sees to where stores may pass each
        // other, and even again only after the last, which the release of
        // a volatile write sees to everywhere.
        public void BeginWrite()
        {
            Volatile.Write(ref _number, _number + 1);
            if (!IsOrdered)
            {
                Interlocked.MemoryBarrier();
            }
        }

        public void EndWrite() => Volatile.Write(ref _number, _number + 1);
    }

    // A unit's file under its file's sequence.
    private sealed class SynchronizedFile(FortranFile inner, FileSequence sequence) : DelegatingFortranFile(inner)
    {
        public override bool IsSynchronized => true;

        public override int Read(long offset, Span<byte> buffer)
        {
            while (true)
            {
                var number = sequence.BeginRead();
                var read = Inner.Read(offset, buffer);
                if (sequence.IsUnchanged(number))
                {
                    return read;
                }
            }
        }

        public override void Write(long offset, ReadOnlySpan<byte> buffer)
        {
            lock (sequence.Gate)
            {
                sequence.BeginWrite();
                try
                {
                    Inner.Write(offset, buffer);
                }
                finally
                {
                    sequence.EndWrite();
                }
            }
        }

        public override void Truncate(long length)
        {
            lock (sequence.Gate)
            {
                sequence.BeginWrite();
                try
                {
                    Inner.Truncate(length);
                }
                finally
                {
                    sequence.EndWrite();
                }
            }
        }
    }
}
