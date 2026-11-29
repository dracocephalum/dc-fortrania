using System.Text;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A file that cannot seek and gives what it holds a piece at a read, as a
/// pipe does, and refuses what such a file is never to be asked. It counts
/// its reads, for tests of how far ahead the runtime asks.
/// </summary>
internal sealed class ChunkedFile(params string[] chunks) : FortranFile
{
    private readonly StringBuilder _written = new();
    private int _next;

    public int Reads { get; private set; }

    public bool IsDisposed { get; private set; }

    public string Written => _written.ToString();

    public override long Length => 0;

    public override bool CanWrite => true;

    public override bool CanSeek => false;

    public override int Read(long offset, Span<byte> buffer)
    {
        Reads++;
        return _next < chunks.Length ? Encoding.ASCII.GetBytes(chunks[_next++], buffer) : 0;
    }

    public override void Write(long offset, ReadOnlySpan<byte> buffer) => _written.Append(Encoding.ASCII.GetString(buffer));

    public override void Truncate(long length) => throw new InvalidOperationException("A file that cannot seek was cut off.");

    protected override void Dispose(bool disposing) => IsDisposed = true;
}
