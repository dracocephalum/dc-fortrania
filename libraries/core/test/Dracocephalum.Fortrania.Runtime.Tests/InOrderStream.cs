namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A stream that takes bytes only in the order they come, as a pipe or a
/// socket does, over another; and that says when a read has begun, for a
/// test that is to act while a read waits.
/// </summary>
internal sealed class InOrderStream(Stream inner) : Stream
{
    // Set when a read begins, and never reset.
    public ManualResetEventSlim Reading { get; } = new();

    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => false;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        Reading.Set();
        return inner.Read(buffer);
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer) => inner.Write(buffer);

    public override void Flush() => inner.Flush();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
            Reading.Dispose();
        }

        base.Dispose(disposing);
    }
}
