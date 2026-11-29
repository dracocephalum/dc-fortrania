using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public class StreamFileTests
{
    [Theory]
    [InlineData(4)]
    [InlineData(100)]
    public void Read_WhenThePositionIsAtTheEndOrPastIt_ShouldReadNothing(long offset)
    {
        // Arrange
        using var stream = new MemoryStream([1, 2, 3, 4]);
        using var sut = new StreamFile(stream);
        var buffer = new byte[4];

        // Act
        var read = sut.Read(offset, buffer);

        // Assert
        read.ShouldBe(0);
        sut.Length.ShouldBe(4);
    }

    [Fact]
    public void Read_WhenTheFileEndsBeforeTheBufferIsFull_ShouldGiveWhatThereIs()
    {
        // Arrange
        using var stream = new MemoryStream([1, 2, 3, 4]);
        using var sut = new StreamFile(stream);
        var buffer = new byte[4];

        // Act
        var read = sut.Read(2, buffer);

        // Assert
        read.ShouldBe(2);
        buffer[..2].ShouldBe([3, 4]);
    }

    [Fact]
    public void Write_WhenRecordsFollowOneAnother_ShouldMoveTheStreamOnlyForTheFirst()
    {
        // Arrange
        using var stream = new CountingStream();
        using var sut = new StreamFile(stream);

        // Act
        sut.Write(8, [1, 2]);
        sut.Write(10, [3, 4]);
        sut.Write(12, [5, 6]);
        sut.Write(0, [7]);

        // Assert
        stream.Moves.ShouldBe(2);
        stream.ToArray().ShouldBe([7, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 5, 6]);
    }

    // Counts how often it is moved, which a buffered stream answers by
    // writing out what it holds.
    private sealed class CountingStream : MemoryStream
    {
        public int Moves { get; private set; }

        public override long Position
        {
            get
            {
                return base.Position;
            }

            set
            {
                Moves++;
                base.Position = value;
            }
        }
    }
}
