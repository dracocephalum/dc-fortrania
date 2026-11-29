namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A provider that keeps its files in memory, takes only the names a test
/// lets it, and remembers what it was asked, for tests of how a request
/// finds its provider and what it carries.
/// </summary>
internal sealed class RecordingFileProvider : IFortranFileProvider
{
    private readonly MemoryFileProvider _files = new();

    /// <summary>Gets or sets what decides whether a request is taken; every request is, unless a test says otherwise.</summary>
    public Func<FortranFileRequest, bool> Filter { get; set; } = _ => true;

    public int Asked { get; private set; }

    public FortranFileRequest? Opened { get; private set; }

    public FortranFileRequest? Deleted { get; private set; }

    public int Flushes { get; private set; }

    public int Count => _files.Count;

    public bool CanProvide(in FortranFileRequest request)
    {
        Asked++;
        return Filter(request);
    }

    public bool Exists(in FortranFileRequest request) => _files.Exists(in request);

    public string Identify(in FortranFileRequest request) => _files.Identify(in request);

    public FortranFile Open(in FortranFileRequest request)
    {
        Opened = request;
        return new OpenedFile(this, _files.Open(in request));
    }

    public void Delete(in FortranFileRequest request)
    {
        Deleted = request;
        _files.Delete(in request);
    }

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
