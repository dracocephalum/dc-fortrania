// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a file name stands for, to every context it is given to: the
/// providers that give files, by name, and the rules that say which
/// provider gives a file and how it is treated. A host makes one once and
/// may give it to any number of contexts, which then find the same files
/// under the same names, and disposes it after them.
/// </summary>
/// <remarks>
/// <para>
/// It is the shared half of a program's input and output. The other half,
/// <see cref="FortranIOContext"/>, is one context's: its units, and a
/// <see cref="FortranIO"/> of its own where its host gave it one, which is
/// asked before this.
/// </para>
/// <para>
/// It holds in memory what its rules say is held: one copy of a file for
/// every unit on it, of whichever context, and what is kept after the last
/// unit is closed. That memory comes from its <see cref="Heap"/>, and is
/// given back when the last unit is closed, when what is kept is let go,
/// <see cref="FileEntries"/>, or when it is disposed.
/// </para>
/// <para>
/// It is as it was made: its providers and rules are given once, and
/// what does not fit is refused then, not at the first <c>OPEN</c>. It is
/// then safe to use from several threads at once with nothing to guard.
/// What the contexts given one may do at once to the files they share
/// through it is one boundary for every provider, which the design has
/// under <i>What several threads may do at once is one boundary</i>:
/// nothing is unsafe, a read is exact while nobody writes that file, and
/// keeping two contexts from writing the same bytes is the host's, unless
/// it is synchronized, <see cref="IsSynchronized"/>.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed partial class FortranIO : IFortranIO, IDisposable
{
    private readonly Rule[] _rules;
    private readonly FortranFileTreatment _treatment;
    private readonly IFortranFileProvider? _console;

    // The rules a context with no tag is asked by, and those of each tag,
    // found once for each tag the first time a context of it opens a file.
    private readonly Rule[] _untagged;
    private readonly ConcurrentDictionary<string, Rule[]> _tagged = new(StringComparer.Ordinal);

    // Whether the options or a rule say who else may have a file, without
    // which no OPEN is ever refused for it; and whether units are counted
    // by file at all, which they are where that is said or the files are
    // synchronized, whose sequences are kept beside the counts.
    private readonly bool _isShareSaid;
    private readonly bool _isCounted;

    // Set under the lock of the shared files, and read with none by an
    // OPEN, which a host is not to run while it disposes this.
    private volatile bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="FortranIO"/> class.</summary>
    /// <param name="options">How files are treated, and the rules. It is read now and not again.</param>
    /// <param name="heap">Where the memory of what is held of a file comes from; the system's own is <see cref="FortranHeap.Native"/>.</param>
    /// <param name="providers">
    /// The providers, each under its <see cref="IFortranFileProvider.Name"/>,
    /// which is one of a kind among them, in no order that means anything.
    /// With none, no file can be opened; none of them is the default one
    /// unless the options name it.
    /// </param>
    /// <param name="ruleConditions">
    /// What a rule's <see cref="FortranFileRule.Condition"/> names, by
    /// name; none where left <see langword="null"/>. It is the one thing
    /// that may be left out, being code, which no settings hold: a host
    /// with no such rule has nothing to give.
    /// </param>
    /// <remarks>
    /// Nothing else has a default, so that what a host gives is what it
    /// said, in its own code as through a container of services.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Two providers have one name, or a name in the options is not
    /// there: of the default provider, or a rule's provider or condition;
    /// or a rule names no provider where there is no default one;
    /// or a rule is none, has an empty pattern or a buffer of fewer bytes
    /// than none; or files are to be mapped from a provider that has no
    /// file of the system's, <see cref="IFortranFileHandleProvider"/>.
    /// </exception>
    public FortranIO(
        FortranIOOptions options,
        IFortranHeap heap,
        IEnumerable<IFortranFileProvider> providers,
        IReadOnlyDictionary<string, FortranFileRequestPredicate>? ruleConditions = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(heap);
        ArgumentNullException.ThrowIfNull(providers);
        Heap = heap;
        FileEntries = new EntryCollection(this);
        IFortranFileProvider[] given = [.. providers];
        var byName = new Dictionary<string, IFortranFileProvider>(StringComparer.Ordinal);
        foreach (var provider in given)
        {
            ArgumentNullException.ThrowIfNull(provider, nameof(providers));
            if (string.IsNullOrEmpty(provider.Name) || !byName.TryAdd(provider.Name, provider))
            {
                throw new ArgumentException($"Two providers are named \"{provider.Name}\", or one has no name; a name is one of a kind.", nameof(providers));
            }
        }

        Providers = given;
        if (options.ConsoleProvider is { } console)
        {
            _console = byName.GetValueOrDefault(console)
                ?? throw new ArgumentException($"The console's provider is named \"{console}\", and no provider has that name.", nameof(options));
        }
        else
        {
            _console = byName.GetValueOrDefault(nameof(ConsoleFileProvider));
        }

        // The default provider is the one the options name, and none where
        // they name none: which provider was given first says nothing.
        if (options.DefaultProvider is { } name)
        {
            DefaultProvider = byName.GetValueOrDefault(name)
                ?? throw new ArgumentException($"The default provider is named \"{name}\", and no provider has that name.", nameof(options));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(options.BufferSize, nameof(options));
        _treatment = new FortranFileTreatment(options.MemoryMode, options.Access, options.MemoryRetention, options.BufferSize, FortranByteOrder.Default, options.Share);
        ByteOrder = options.ByteOrder;
        IsSynchronized = options.IsSynchronized;
        if (!CanHold(DefaultProvider, in _treatment))
        {
            throw new ArgumentException($"The files are to be mapped, and the default provider, {DefaultProvider?.Name}, has no file of the system's to map.", nameof(options));
        }

        var rules = options.Rules ?? [];
        _rules = new Rule[rules.Count];
        for (var index = 0; index < rules.Count; index++)
        {
            if (Check(rules[index], byName, ruleConditions) is { } refusal)
            {
                throw new ArgumentException($"Rule {index + 1}: {refusal}", nameof(options));
            }

            // Where there is no default provider, a rule that names none
            // would give the files it takes to nobody.
            if (DefaultProvider is null && rules[index] is { Provider: null })
            {
                throw new ArgumentException($"Rule {index + 1}: it names no provider, and there is no default provider to give its files.", nameof(options));
            }

            _rules[index] = Make(rules[index], index, byName, ruleConditions);
            var provider = _rules[index].Provider ?? DefaultProvider;
            if (!CanHold(provider, _rules[index].Treatment))
            {
                throw new ArgumentException($"Rule {index + 1}: its files are to be mapped, and its provider, {provider?.Name}, has no file of the system's to map.", nameof(options));
            }
        }

        Rules = [.. rules];
        _untagged = Array.FindAll(_rules, rule => rule.Tags is null);
        _isShareSaid = _treatment.Share != FortranFileShare.ReadWrite || Array.Exists(_rules, rule => rule.Treatment.Share != FortranFileShare.ReadWrite);
        _isCounted = _isShareSaid || IsSynchronized;
    }

    /// <summary>Gets the providers, as they were given.</summary>
    public IReadOnlyList<IFortranFileProvider> Providers { get; }

    /// <summary>Gets the provider that takes every file no rule gives to another; none where the options name none, <see cref="FortranIOOptions.DefaultProvider"/>.</summary>
    public IFortranFileProvider? DefaultProvider { get; }

    /// <summary>Gets the rules, in the order they are asked.</summary>
    public IReadOnlyList<FortranFileRule> Rules { get; }

    /// <summary>Gets where the memory of what is held of a file comes from.</summary>
    public IFortranHeap Heap { get; }

    /// <summary>
    /// Gets the files: every file a unit of any context has open through
    /// this, however it is held, and what is kept in memory after the last
    /// unit on a file is closed, which a host reads and lets go of.
    /// </summary>
    public FortranFileEntryCollection FileEntries { get; }

    /// <summary>
    /// Gets a value indicating whether a read of a file through this sees
    /// each write to it whole, and two writes come one after the other,
    /// <see cref="FortranIOOptions.IsSynchronized"/>.
    /// </summary>
    public bool IsSynchronized { get; }

    /// <summary>
    /// Gets the order unformatted files hold the bytes of their numbers
    /// in, for every context given this that says none of its own, where
    /// neither a file, a rule nor an <c>OPEN</c> says one;
    /// <see cref="FortranByteOrder.Default"/> is the order of the machine.
    /// </summary>
    public FortranByteOrder ByteOrder { get; }

    /// <summary>
    /// Gives back everything held in memory, with what was written written
    /// back first where it goes back, and opens nothing more.
    /// </summary>
    /// <remarks>
    /// No statement of a context given this may run meanwhile, as with
    /// any object that is disposed: a host disposes its contexts first. A
    /// unit still connected to a file held here is left with no memory
    /// under it, and its next statement fails with a status; it is never
    /// read from memory given back. A file a unit has with nothing held,
    /// its own handle on the disk say, is that unit's and is closed with
    /// it.
    /// </remarks>
    /// <exception cref="IOException">What was written could not be written back to a file; everything is given back all the same.</exception>
    public void Dispose()
    {
        SharedFile[] files;
        lock (_sharedLock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            files = [.. _live];
            _live.Clear();
            _shared.Clear();
            _hidden.Clear();
            _names.Clear();
            _keys.Clear();
        }

        SnapshotBlock[] blocks;
        lock (_snapshotsLock)
        {
            blocks = [.. _liveBlocks];
            _liveBlocks.Clear();
            _snapshots.Clear();
            foreach (var block in blocks)
            {
                foreach (var file in block.Files)
                {
                    file.Revoke();
                }
            }
        }

        // Every file is given back, whatever one of them throws; the first
        // that threw is thrown when all are.
        ExceptionDispatchInfo? thrown = null;
        foreach (var file in files)
        {
            try
            {
                file.Dispose();
            }
            catch (Exception exception)
            {
                thrown ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        foreach (var block in blocks)
        {
            block.Dispose();
        }

        thrown?.Throw();
    }

    // Which provider gives the file a request is for, and how it is
    // treated: as the first rule that takes it says, or the options. The
    // units a program starts with are the console's provider's where
    // there is one, whatever the rules say, and nobody's where there is
    // none.
    internal IFortranFileProvider? Resolve(in FortranFileRequest request, out FortranFileTreatment treatment)
    {
        treatment = _treatment;
        if (request.StandardUnit != FortranStandardUnit.None)
        {
            return _console;
        }

        var rules = request.Tag is { } tag ? _tagged.GetOrAdd(tag, FilterRules, _rules) : _untagged;
        foreach (var rule in rules)
        {
            if (rule.Takes(in request))
            {
                treatment = rule.Treatment;
                return rule.Provider ?? DefaultProvider;
            }
        }

        return DefaultProvider;
    }

    // The rule a file was taken by, where one was.
    internal FortranFileRule? GetRule(int index) => index < 0 ? null : Rules[index];

    // The rules a context of a tag is asked by, in their order: those that
    // name no tag and those that name it.
    private static Rule[] FilterRules(string tag, Rule[] rules) =>
        Array.FindAll(rules, rule => rule.Tags is null || rule.Tags.Contains(tag));

    // Whether a provider can give its files as a treatment says: any can
    // be read whole into memory, and only one whose files are the
    // system's can be mapped.
    private static bool CanHold(IFortranFileProvider? provider, in FortranFileTreatment treatment) =>
        treatment.MemoryMode != FortranFileMemoryMode.Mapped || provider is null or IFortranFileHandleProvider;

    // What is wrong with a rule, in words; nothing where it can be made.
    private static string? Check(
        FortranFileRule? rule,
        Dictionary<string, IFortranFileProvider> byName,
        IReadOnlyDictionary<string, FortranFileRequestPredicate>? conditions) => rule switch
        {
            null => "it is none.",
            { Path.Length: 0 } => "its path is a pattern, or is left out.",
            { BufferSize: < 0 } => "its buffer is of no bytes or more.",
            { Provider: { } named } when !byName.ContainsKey(named) => $"its provider is named \"{named}\", and no provider has that name.",
            { Condition: { } named } when conditions is null || !conditions.ContainsKey(named) => $"its condition is named \"{named}\", and no condition was given under that name.",
            { Tags: { } tags } when tags.Count == 0 || tags.Any(string.IsNullOrEmpty) => "its tags are one or more, none of them empty, or are left out.",
            _ => null,
        };

    private Rule Make(FortranFileRule rule, int index, Dictionary<string, IFortranFileProvider> byName, IReadOnlyDictionary<string, FortranFileRequestPredicate>? conditions)
    {
        return new Rule(
            rule,
            rule.Tags is null ? null : new HashSet<string>(rule.Tags, StringComparer.Ordinal),
            rule.Path is null ? null : new FortranFilePathPattern(rule.Path),
            rule.Condition is null || conditions is null ? null : conditions[rule.Condition],
            rule.Provider is null ? null : byName[rule.Provider],
            new FortranFileTreatment(
                rule.MemoryMode ?? _treatment.MemoryMode,
                rule.Access ?? _treatment.Access,
                rule.MemoryRetention ?? _treatment.MemoryRetention,
                rule.BufferSize ?? _treatment.BufferSize,
                rule.ByteOrder ?? FortranByteOrder.Default,
                rule.Share ?? _treatment.Share,
                index));
    }

    // A rule as it is asked: its pattern taken apart, its condition and
    // provider found by name, and what it says of a file's treatment with
    // what it leaves out taken from the options.
    private sealed class Rule(
        FortranFileRule said,
        HashSet<string>? tags,
        FortranFilePathPattern? path,
        FortranFileRequestPredicate? condition,
        IFortranFileProvider? provider,
        FortranFileTreatment treatment)
    {
        public IFortranFileProvider? Provider => provider;

        public FortranFileTreatment Treatment => treatment;

        // The tags of the contexts it takes, which are asked once for each
        // tag and not at an OPEN; every context where none.
        public HashSet<string>? Tags => tags;

        public bool Takes(in FortranFileRequest request)
        {
            // An INQUIRE by file names no unit, and says nothing of the
            // rest an OPEN says either.
            var isInquiry = request.Unit is null;
            if ((said.Status is { } status && (isInquiry || request.Status != status))
                || (said.AccessMethod is { } method && (isInquiry || request.AccessMethod != method))
                || (said.Form is { } form && (isInquiry || request.Form != form))
                || (said.Unit is { } unit && request.Unit != unit)
                || (said.IsImplicit is { } isImplicit && request.IsImplicit != isImplicit))
            {
                return false;
            }

            if (said.ProgramUnit is { } name && !string.Equals(request.ProgramUnit.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return (path is null || path.IsMatch(request.Name)) && (condition is null || condition(in request));
        }
    }
}
