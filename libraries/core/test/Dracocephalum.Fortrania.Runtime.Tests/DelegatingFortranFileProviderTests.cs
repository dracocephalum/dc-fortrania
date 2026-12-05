using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public unsafe class DelegatingFortranFileProviderTests
{
    [Fact]
    public void Open_WhenADerivedProviderChangesTheRequest_ShouldHandTheChangedOneOn()
    {
        // Arrange
        var files = new MemoryFileProvider(FortranHeap.Native);
        var sut = new PrefixingProvider(files);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(PrefixingProvider) }, providers: [sut]));
        int exist;

        // Act
        io.Open(Caller, 11, file: "a"u8, status: "NEW"u8).ShouldBe(0);
        io.InquireFile(Caller, "a"u8, exist: &exist).ShouldBe(0);

        // Assert: the name is changed where the file is opened and nowhere
        // else, so the provider it is handed on to has it under the changed
        // name and is asked about the one the program gave.
        files.Exists(FileRequests.Request("kept/a")).ShouldBeTrue();
        files.Exists(FileRequests.Request("a")).ShouldBeFalse();
        exist.ShouldBe(1);
    }

    [Fact]
    public void Open_WhenADerivedProviderWrapsTheFile_ShouldSeeEveryRecordAndNoItem()
    {
        // Arrange
        var sut = new PrefixingProvider(new MemoryFileProvider(FortranHeap.Native));
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(PrefixingProvider) }, providers: [sut]));
        var first = 1;
        var second = 2;
        io.Open(Caller, 11, file: "a"u8, access: "DIRECT"u8, recl: 8).ShouldBe(0);

        // Act
        io.WriteUnformatted(Caller, 11, 1);
        io.Put(&first, 4, 4);
        io.Put(&second, 4, 4);
        io.EndWrite().ShouldBe(0);
        io.Flush();
        io.Close(Caller, 11).ShouldBe(0);

        // Assert
        var file = sut.Last.ShouldNotBeNull();
        file.Writes.ShouldBe(1);
        file.Flushes.ShouldBe(1);
        file.IsDisposed.ShouldBeTrue();
        file.CanSeek.ShouldBeTrue();
        file.CanWrite.ShouldBeTrue();
    }

    [Fact]
    public void Members_WhenNotOverridden_ShouldAllGoToTheInnerProvider()
    {
        // Arrange
        var inner = new RecordingFileProvider();
        var sut = new Bare(inner);
        using var io = new FortranIOContext(TestFortran.CreateIO(new FortranIOOptions { DefaultProvider = nameof(Bare) }, providers: [sut]));

        // Act
        io.Open(Caller, 11, file: "a"u8, status: "NEW"u8).ShouldBe(0);
        io.Close(Caller, 11, status: "DELETE"u8).ShouldBe(0);

        // Assert
        sut.Inner.ShouldBeSameAs(inner);
        inner.Asked.ShouldBe(4); // named, asked whether it is there, opened and deleted
        inner.Opened?.Name.ShouldBe("a");
        inner.Deleted?.Name.ShouldBe("a");
        inner.Count.ShouldBe(0);
    }

    private sealed class Bare(IFortranFileProvider inner) : DelegatingFortranFileProvider(inner);

    // Keeps every file under a folder of its own, and counts what is done
    // to the last one opened.
    private sealed class PrefixingProvider(IFortranFileProvider inner) : DelegatingFortranFileProvider(inner)
    {
        public CountingFile? Last { get; private set; }

        public override FortranFile Open(in FortranFileRequest request)
        {
            Last = new CountingFile(base.Open(request with { Name = "kept/" + request.Name }));
            return Last;
        }

        public override bool Exists(in FortranFileRequest request) => base.Exists(request with { Name = "kept/" + request.Name });
    }

    private sealed class CountingFile(FortranFile inner) : DelegatingFortranFile(inner)
    {
        public int Writes { get; private set; }

        public int Flushes { get; private set; }

        public bool IsDisposed { get; private set; }

        public override void Write(long offset, ReadOnlySpan<byte> buffer)
        {
            Writes++;
            base.Write(offset, buffer);
        }

        public override void Flush()
        {
            Flushes++;
            base.Flush();
        }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
