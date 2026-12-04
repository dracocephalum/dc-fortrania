namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Makes what a test needs of the runtime and does not say: a
/// <see cref="FortranIO"/> whose constructor leaves nothing to a default,
/// with what a test leaves out filled in, so that a test says only what it
/// is about.
/// </summary>
internal static class TestFortran
{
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
}
