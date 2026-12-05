using System.Runtime.CompilerServices;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Makes what a test needs of the runtime and does not say: a
/// <see cref="FortranIO"/> whose constructor leaves nothing to a default,
/// with what a test leaves out filled in, and a stream or bytes under a
/// name for one context, so that a test says only what it is about.
/// </summary>
internal static class TestFortran
{
    // The providers of each context a test mounted something for, which
    // go when the context does.
    private static readonly ConditionalWeakTable<FortranIOContext, Mounts> Mounted = [];

    /// <summary>
    /// Makes a <see cref="FortranIO"/>. Left out, the options are as they
    /// are made, the heap is the system's own, and the providers are one of
    /// the disk's files, which is then the default one where the options
    /// name none.
    /// </summary>
    public static FortranIO CreateIO(
        FortranIOOptions? options = null,
        FortranHeap? heap = null,
        IEnumerable<IFortranFileProvider>? providers = null,
        IReadOnlyDictionary<string, FortranFileRequestPredicate>? ruleConditions = null)
    {
        options ??= new FortranIOOptions();
        if (providers is null)
        {
            providers = [new DiskFileProvider()];
            options = options.DefaultProvider is null ? WithDefaultProvider(options, nameof(DiskFileProvider)) : options;
        }

        return new FortranIO(options, heap ?? FortranHeap.Native, providers, ruleConditions);
    }

    /// <summary>
    /// Gives a stream a file name for one context: mounted in a
    /// <see cref="FortranIO"/> of the context's own, which takes the names
    /// mounted so and leaves every other to the shared one. The stream is
    /// the test's, and is left open.
    /// </summary>
    public static void Mount(this FortranIOContext io, string name, Stream stream)
    {
        var mounts = GetMounts(io);
        mounts.Memory.Unmount(name);
        mounts.Streams.Mount(name, stream, leaveOpen: true);
    }

    /// <summary>Gives bytes a file name for one context, to be read and not written, as <see cref="Mount(FortranIOContext, string, Stream)"/> does a stream.</summary>
    public static void Mount(this FortranIOContext io, string name, ReadOnlyMemory<byte> bytes)
    {
        var mounts = GetMounts(io);
        mounts.Streams.Unmount(name);
        mounts.Memory.Mount(name, bytes);
    }

    private static Mounts GetMounts(FortranIOContext io)
    {
        if (Mounted.TryGetValue(io, out var mounts))
        {
            return mounts;
        }

        mounts = new Mounts();
        var options = new FortranIOOptions
        {
            Rules =
            [
                new FortranFileRule { Condition = nameof(StreamFileProvider), Provider = nameof(StreamFileProvider) },
                new FortranFileRule { Condition = nameof(MemoryFileProvider), Provider = nameof(MemoryFileProvider) },
            ],
        };
        var conditions = new Dictionary<string, FortranFileRequestPredicate>
        {
            [nameof(StreamFileProvider)] = (in FortranFileRequest request) => mounts.Streams.Exists(in request),
            [nameof(MemoryFileProvider)] = (in FortranFileRequest request) => mounts.Memory.Exists(in request),
        };
        io.Local = new FortranIO(options, FortranHeap.Native, [mounts.Streams, mounts.Memory], conditions);
        Mounted.Add(io, mounts);
        return mounts;
    }

    // The options a test gave are left as they are: it may make another
    // FortranIO of them.
    private static FortranIOOptions WithDefaultProvider(FortranIOOptions options, string name) => new()
    {
        DefaultProvider = name,
        ConsoleProvider = options.ConsoleProvider,
        MemoryMode = options.MemoryMode,
        Access = options.Access,
        MemoryRetention = options.MemoryRetention,
        Share = options.Share,
        IsSynchronized = options.IsSynchronized,
        BufferSize = options.BufferSize,
        ByteOrder = options.ByteOrder,
        Rules = options.Rules,
    };

    private sealed class Mounts
    {
        public StreamFileProvider Streams { get; } = new();

        public MemoryFileProvider Memory { get; } = new(FortranHeap.Native);
    }
}
