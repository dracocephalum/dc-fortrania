using System.Runtime.InteropServices;
using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class MemoryRegionFileTests
{
    [Fact]
    public void Read_WhenAskedAtAnyOffset_ShouldCopyWhatTheRegionHoldsAndNothingPastItsEnd()
    {
        // Arrange
        var memory = (byte*)NativeMemory.Alloc(8);
        new Span<byte>(memory, 8).Fill(7);
        memory[6] = 1;
        memory[7] = 2;
        using var sut = new MemoryRegionFile(memory, 8);
        Span<byte> buffer = stackalloc byte[4];

        // Act
        var whole = sut.Read(0, buffer);
        var first = buffer[0];
        var atEnd = sut.Read(6, buffer);
        var past = sut.Read(8, buffer);

        // Assert
        (sut.Length, sut.CanWrite, sut.CanSeek).ShouldBe((8L, false, true));
        (whole, first, atEnd, past).ShouldBe((4, (byte)7, 2, 0));
        (buffer[0], buffer[1]).ShouldBe(((byte)1, (byte)2));
        ((nint)sut.Address).ShouldBe((nint)memory);
        NativeMemory.Free(memory);
    }

    [Fact]
    public void Write_WhenTheRegionMayBeWritten_ShouldChangeItWhereItLiesAndKeepItsLength()
    {
        // Arrange
        var memory = (byte*)NativeMemory.AllocZeroed(8);
        using var writable = new MemoryRegionFile(memory, 8, canWrite: true);
        using var readable = new MemoryRegionFile(memory, 8);

        // Act
        writable.Write(4, [1, 2, 3, 4]);
        writable.Truncate(8);

        // Assert
        (memory[4], memory[7]).ShouldBe(((byte)1, (byte)4));
        Should.Throw<IOException>(() => writable.Write(6, [1, 2, 3]));
        Should.Throw<NotSupportedException>(() => writable.Truncate(4));
        Should.Throw<NotSupportedException>(() => readable.Write(0, [1]));
        NativeMemory.Free(memory);
    }

    [Fact]
    public void Dispose_WhenTheRegionHasAnOwner_ShouldDisposeItOnceAndRefuseWhatComesAfter()
    {
        // Arrange
        var owner = new Owner();
        var sut = new MemoryRegionFile(owner.Memory, 4, canWrite: false, owner);

        // Act
        sut.Dispose();
        sut.Dispose();

        // Assert
        owner.Disposed.ShouldBe(1);
        Should.Throw<ObjectDisposedException>(() => sut.Read(0, new byte[1]));
    }

    [Fact]
    public void Constructor_WhenTheRegionIsEmptyOrIsNoRegion_ShouldTakeTheOneAndRefuseTheOther()
    {
        // Act
        using var empty = new MemoryRegionFile(null, 0);

        // Assert
        empty.Read(0, new byte[4]).ShouldBe(0);
        Should.Throw<ArgumentNullException>(() => new MemoryRegionFile(null, 4));
        Should.Throw<ArgumentOutOfRangeException>(() => new MemoryRegionFile(null, -1));
    }

    private sealed class Owner : IDisposable
    {
        public byte* Memory { get; } = (byte*)NativeMemory.AllocZeroed(4);

        public int Disposed { get; private set; }

        public void Dispose()
        {
            Disposed++;
            NativeMemory.Free(Memory);
        }
    }
}
