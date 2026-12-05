namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A provider that keeps its files in memory, under a name a test gives
/// it, and remembers what it was asked, for tests of how a request finds
/// its provider and what it carries.
/// </summary>
internal sealed class RecordingFileProvider : IFortranFileProvider, IDisposable
{
    private readonly MemoryFileProvider _files = new(FortranHeap.Native);

    /// <summary>Gets the name rules give it files by; its type's unless a test says another.</summary>
    public string Name { get; init; } = nameof(RecordingFileProvider);

    /// <summary>Gets how many times it was asked anything.</summary>
    public int Asked { get; private set; }

    public FortranFileRequest? Opened { get; private set; }

    public FortranFileRequest? Deleted { get; private set; }

    public int Flushes { get; private set; }

    public int Count => _files.Count;

    public bool Exists(in FortranFileRequest request)
    {
        Asked++;
        return _files.Exists(in request);
    }

    public string Identify(in FortranFileRequest request)
    {
        Asked++;
        return _files.Identify(in request);
    }

    public FortranFile Open(in FortranFileRequest request)
    {
        Asked++;
        Opened = request;
        return new OpenedFile(this, _files.Open(in request));
    }

    public void Delete(in FortranFileRequest request)
    {
        Asked++;
        Deleted = request;
        _files.Delete(in request);
    }

    public void Dispose() => _files.Dispose();

    // Hands everything on to the file in memory, and counts the flushes.
    private sealed class OpenedFile(RecordingFileProvider owner, FortranFile file) : FortranFile
    {
        public override long Length => file.Length;

        public override bool CanWrite => file.CanWrite;

        public override int Read(long offset, Span<byte> buffer) => file.Read(offset, buffer);

        public override void Write(long offset, ReadOnlySpan<byte> buffer) => file.Write(offset, buffer);

        public override void Truncate(long length) => file.Truncate(length);

        public override void Flush() => owner.Flushes++;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                file.Dispose();
            }
        }
    }
}
