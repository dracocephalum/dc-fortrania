namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// A provider that gives a writer and a reader of a test's for the screen
/// and keyboard, takes no request for a file, and remembers what it was
/// asked for.
/// </summary>
internal sealed class ScreenFileProvider(TextWriter output, TextReader? input = null) : IFortranFileProvider
{
    public List<FortranFileRequest> Opened { get; } = [];

    public int Disposed { get; private set; }

    public int Flushes { get; private set; }

    public bool CanProvide(in FortranFileRequest request) => request.StandardUnit != FortranStandardUnit.None;

    public bool Exists(in FortranFileRequest request) => true;

    public string Identify(in FortranFileRequest request) => request.StandardUnit.ToString();

    public FortranFile Open(in FortranFileRequest request)
    {
        Opened.Add(request);
        return new Given(this, request.StandardUnit == FortranStandardUnit.Input
            ? new TextReaderFile(input ?? TextReader.Null)
            : new TextWriterFile(output));
    }

    public void Delete(in FortranFileRequest request)
    {
    }

    // Counts when the runtime lets go of what it was given, and when it
    // has it hand on what it holds.
    private sealed class Given(ScreenFileProvider owner, FortranFile file) : DelegatingFortranFile(file)
    {
        public override void Flush()
        {
            owner.Flushes++;
            base.Flush();
        }

        protected override void Dispose(bool disposing)
        {
            owner.Disposed++;
            base.Dispose(disposing);
        }
    }
}
