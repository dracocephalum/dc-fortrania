using System.Diagnostics.CodeAnalysis;
using Shouldly;
using static Dracocephalum.Fortrania.Runtime.Tests.FileRequests;
using static Dracocephalum.Fortrania.Runtime.Tests.ProgramUnits;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// An input and output that is a host's own from the ground up, with
/// nothing of the runtime's under it: what a context asks of it, and in
/// what order.
/// </summary>
public unsafe class IFortranIOTests
{
    [Fact]
    public void Open_WhenAContextIsGivenAnIOOfTheHostsOwn_ShouldInquireOpenReadAndCloseThroughItsConnections()
    {
        // Arrange
        var sut = new OwnIO { ["table.bin"] = [1, 2, 3, 4] };
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, sut);
        var io = context.IO;
        var record = stackalloc byte[4];
        int exist, opened, number;

        // Act
        io.InquireFile(Caller, "table.bin"u8, exist: &exist, opened: &opened).ShouldBe(0);
        var before = (exist, opened);
        io.Open(Caller, 11, file: "table.bin"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);
        io.ReadUnformatted(Caller, 11, 1);
        io.Get(record, 4, 1);
        io.EndRead().ShouldBe(0);
        io.InquireFile(Caller, "table.bin"u8, opened: &opened, number: &number).ShouldBe(0);
        var whileOpen = (opened, number, sut.Held);
        var none = io.Open(Caller, 12, file: "none.bin"u8, status: "OLD"u8);
        io.Close(Caller, 11).ShouldBe(0);

        // Assert: every connection given was disposed, the two of an
        // INQUIRE and the one of an OPEN that failed among them, and the
        // file one opened with it.
        before.ShouldBe((1, 0));
        new ReadOnlySpan<byte>(record, 4).ToArray().ShouldBe([1, 2, 3, 4]);
        whileOpen.ShouldBe((1, 11, 1));
        none.ShouldNotBe(0);
        (sut.Given, sut.Closed, sut.Held, sut.FilesDisposed).ShouldBe((4, 4, 0, 1));
    }

    [Fact]
    public void Close_WhenTheFileIsToBeDeleted_ShouldDeleteItThroughItsConnection()
    {
        // Arrange
        var sut = new OwnIO { ["table.bin"] = [1, 2, 3, 4] };
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, sut);
        context.IO.Open(Caller, 11, file: "table.bin"u8, status: "OLD"u8, access: "DIRECT"u8, recl: 4).ShouldBe(0);

        // Act
        var status = context.IO.Close(Caller, 11, status: "DELETE"u8);

        // Assert
        (status, sut.Has("table.bin"), sut.Given, sut.Closed, sut.Held).ShouldBe((0, false, 1, 1, 0));
    }

    [Fact]
    public void Local_WhenAContextsOwnIOIsTheHostsOwn_ShouldLeaveWhatItDoesNotTakeToTheSharedOne()
    {
        // Arrange
        var files = new MemoryFileProvider(FortranHeap.Native);
        MakeFile(files, "shared.bin", [9]);
        using var shared = new FortranIO(new FortranIOOptions { DefaultProvider = nameof(MemoryFileProvider) }, FortranHeap.Native, [files]);
        using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, shared);
        context.IO.Local = new OwnIO { ["own.bin"] = [1] };
        int own, other, neither;

        // Act
        context.IO.InquireFile(Caller, "own.bin"u8, exist: &own).ShouldBe(0);
        context.IO.InquireFile(Caller, "shared.bin"u8, exist: &other).ShouldBe(0);
        context.IO.InquireFile(Caller, "neither.bin"u8, exist: &neither).ShouldBe(0);

        // Assert
        (own, other, neither).ShouldBe((1, 1, 0));
    }

    // Files that are arrays under names, and nothing of the runtime's:
    // no provider, no rule. It counts the connections it gives, those
    // disposed, those that have a file, and the files disposed.
    private sealed class OwnIO : IFortranIO
    {
        private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);

        public int Given { get; private set; }

        public int Closed { get; private set; }

        public int Held { get; private set; }

        public int FilesDisposed { get; private set; }

        public byte[] this[string name]
        {
            set => _files[name] = value;
        }

        public bool Has(string name) => _files.ContainsKey(name);

        public bool TryResolve(in FortranFileRequest request, [NotNullWhen(true)] out IFortranFileConnection? connection)
        {
            // It takes what it has and nothing else, so that as a
            // context's own it leaves the rest to the shared one; as the
            // shared one it is asked last, and takes every name.
            if (!_files.ContainsKey(request.Name) && !ReferenceEquals(request.IO.Shared, this))
            {
                connection = null;
                return false;
            }

            Given++;
            connection = new OwnConnection(this, request.Name);
            return true;
        }

        private sealed class OwnConnection(OwnIO owner, string name) : IFortranFileConnection
        {
            private FortranFile? _file;
            private bool _isDisposed;

            public FortranByteOrder ByteOrder => FortranByteOrder.Default;

            public bool IsEquivalentTo(IFortranFileConnection other) => other is OwnConnection own && own.Name == Name;

            public bool Exists() => owner._files.ContainsKey(Name);

            public FortranFile Open()
            {
                if (!owner._files.TryGetValue(Name, out var bytes))
                {
                    throw new FileNotFoundException($"There is no file {Name}.", Name);
                }

                owner.Held++;
                return _file = new MemoryFile(bytes);
            }

            public void Dispose()
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                owner.Closed++;
                if (_file is { } file)
                {
                    file.Dispose();
                    owner.FilesDisposed++;
                    owner.Held--;
                }
            }

            public void Delete(FortranProgramUnit programUnit)
            {
                Dispose();
                owner._files.Remove(Name);
            }

            private string Name { get; } = name;
        }
    }
}
