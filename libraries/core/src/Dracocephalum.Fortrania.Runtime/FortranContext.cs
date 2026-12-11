// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What the translated libraries of one program share, as the libraries a
/// FORTRAN program is linked from share its process: one set of units, one
/// screen and keyboard, and the memory their variables are kept in between
/// calls. A translated library is given a context when it is made and uses
/// what it finds there; it decides nothing about it. Two contexts are two
/// programs that know nothing of each other, and there is no context that
/// nobody made: whoever wants one makes it and keeps it.
/// </summary>
/// <remarks>
/// A context serves one caller at a time, and with it every library made
/// over it.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed partial class FortranContext : IDisposable
{
    // A handle is a place in the table of contexts and the turn that place
    // is on, so that the handle of a context that is gone is told from the
    // handle of the one that took its place.
    private const int PlaceBits = 20;
    private const int PlaceMask = (1 << PlaceBits) - 1;

    private static readonly Lock Registry = new();

    // How many types of library have been given a place so far, in any
    // context: a type's place is the same in all of them.
    private static int _places;

    private static FortranContext?[] _contexts = new FortranContext?[8];
    private static int[] _turns = new int[8];

    private IFortranLibrary?[] _libraries = new IFortranLibrary?[4];
    private nint _handle;
    private bool _isDisposed;

    // Whether a PAUSE that nobody is told of is asked about at the
    // keyboard: where the context uses the console.
    private bool _asksAtKeyboard;

    /// <summary>Initializes a new instance of the <see cref="FortranContext"/> class as a host has decided it.</summary>
    /// <param name="options">What the program is given. It is read now and not again.</param>
    /// <param name="heap">
    /// Where the context's memory comes from, which other contexts may be
    /// given too; the system's own is <see cref="FortranHeap.Native"/>.
    /// </param>
    /// <param name="io">
    /// What decides what a file name stands for, which other contexts may
    /// be given too. It is its maker's to dispose, after the contexts it
    /// was given to.
    /// </param>
    /// <remarks>
    /// The options come first and the services the context is given after
    /// them, and none has a default: what a host gives is what it said, in
    /// its own code as through a container of services.
    /// </remarks>
    public FortranContext(FortranContextOptions options, IFortranHeap heap, IFortranIO io)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(heap);
        ArgumentNullException.ThrowIfNull(io);
        ArgumentOutOfRangeException.ThrowIfNegative(options.CallbackDepth, nameof(options));
        IO = new FortranIOContext(io) { Context = this, Tag = options.Tag };
        Heap = new FortranHeapContext(heap);
        StateMemory = new StateMemory(Heap);
        SharedMemory = new FortranSharedMemoryContext(Heap);
        DynamicLayoutArena = new DynamicLayoutArena(Heap) { Chosen = options.AutomaticBufferPlacement };
        StaticLayoutArena = new StaticLayoutArena(Heap, DynamicLayoutArena, options.LocalBufferPlacement, options.CallbackDepth);
        Name = options.Name ?? string.Empty;
        Properties = options.Properties.ToFrozenDictionary(StringComparer.Ordinal);
        IO.RecordLengthUnit = options.RecordLengthUnit;
        try
        {
            IO.ImplicitOpenFileNameTemplate = options.ImplicitOpenFileNameTemplate is { } template
                ? FortranFileNameTemplate.Parse(template, Environment.GetEnvironmentVariable)
                : null;
        }
        catch (FormatException exception)
        {
            throw new ArgumentException(exception.Message, nameof(options), exception);
        }

        IO.ByteOrder = options.ByteOrder;
        OSPlatform = options.OSPlatform;
        if (options.NewLine is { } ending)
        {
            IO.NewLine = ending;
        }
        else if (OSPlatform is not null)
        {
            // Unset, it is the machine's line ending already.
            IO.NewLine = IsOSPlatform("windows") ? "\r\n" : "\n";
        }

        if (options.UsesConsole)
        {
            IO.UseConsole();
            _asksAtKeyboard = true;
        }

        CommandLine = options.CommandLine;
        AllowsCommands = options.AllowsCommands;
        Clock = options.Clock ?? TimeProvider.System;
    }

    /// <summary>
    /// Gets the name the host gave the context, by which its code tells one
    /// running program from another; empty where it gave none. The runtime
    /// reads it nowhere.
    /// </summary>
    public string Name { get; } = string.Empty;

    /// <summary>
    /// Gets what else the host gave the context to be told apart by, each
    /// under a name. They are the host's own and the runtime reads none of
    /// them. Which there are is settled when the context is made; an
    /// object among them is the host's still, and may change.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Properties { get; } = FrozenDictionary<string, object?>.Empty;

    /// <summary>Gets the program's input and output: its units, files, screen and keyboard.</summary>
    public FortranIOContext IO { get; }

    /// <summary>
    /// Gets the memory the context holds: what <see cref="StateMemory"/>
    /// and <see cref="StaticLayoutArena"/> hand out is taken from it, and it says how
    /// much that is and of what.
    /// </summary>
    public FortranHeapContext Heap { get; }

    /// <summary>Gets the memory the program's libraries keep their variables in between calls.</summary>
    public StateMemory StateMemory { get; }

    /// <summary>Gets the storage the program's libraries share by name: its common blocks.</summary>
    public FortranSharedMemoryContext SharedMemory { get; }

    /// <summary>Gets the arena the program's procedures keep their local buffers in when those are not on the stack.</summary>
    public StaticLayoutArena StaticLayoutArena { get; }

    /// <summary>
    /// Gets the arena of frames: where a call takes its working buffers
    /// when it needs buffers of its own, since its procedure may be
    /// running twice at once.
    /// </summary>
    public DynamicLayoutArena DynamicLayoutArena { get; }

    /// <summary>
    /// Gets the operating system the program takes itself to be on, as its
    /// host gave it; <see langword="null"/> where it is the machine's.
    /// </summary>
    public OSPlatform? OSPlatform { get; }

    /// <summary>
    /// Gets the processor architecture the program runs as, which is the
    /// process's: an x64 process on an Arm machine is x64. A host cannot
    /// change it, since a variant translated for another architecture
    /// would run on this one all the same.
    /// </summary>
    public Architecture ProcessArchitecture { get; } = RuntimeInformation.ProcessArchitecture;

    /// <summary>
    /// Tells whether the program takes itself to be on an operating system:
    /// what chooses between the variants of a procedure translated for
    /// several platforms, when a library is made.
    /// </summary>
    /// <param name="name">The system's name as .NET gives it, <c>windows</c>, <c>linux</c> or <c>macos</c> say, in any case.</param>
    /// <returns>
    /// Where <see cref="OSPlatform"/> is set, whether it has that name,
    /// <c>macos</c> and <c>osx</c> being one; otherwise whether the machine
    /// is that system, as <see cref="OperatingSystem.IsOSPlatform(string)"/>
    /// answers.
    /// </returns>
    public bool IsOSPlatform(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return OSPlatform is { } platform
            ? IsSameOSPlatform(platform.ToString(), name)
            : OperatingSystem.IsOSPlatform(name);
    }

    /// <summary>
    /// Gets a value that stands for the context where an object cannot be
    /// passed, in code that is not .NET above all. <see cref="FromHandle"/>
    /// gives the context back. The value means nothing in itself, is never
    /// zero, and stops standing for the context when it is disposed.
    /// </summary>
    /// <remarks>
    /// The handles of every context are in one table, which contexts made
    /// and disposed on any threads share: a handle is given under a lock,
    /// and <see cref="FromHandle"/> looks one up without it, from any
    /// thread.
    /// </remarks>
    public nint Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_handle != 0)
            {
                return _handle;
            }

            lock (Registry)
            {
                if (_handle == 0)
                {
                    var place = Array.IndexOf(_contexts, null);
                    if (place < 0)
                    {
                        place = _contexts.Length;
                        if (place > PlaceMask)
                        {
                            throw new InvalidOperationException("Too many contexts have handles at once.");
                        }

                        // A reader may hold the old tables, which stay as
                        // they were; the new ones are put in place whole.
                        var contexts = new FortranContext?[place * 2];
                        var turns = new int[place * 2];
                        _contexts.CopyTo(contexts, 0);
                        _turns.CopyTo(turns, 0);
                        Volatile.Write(ref _turns, turns);
                        Volatile.Write(ref _contexts, contexts);
                    }

                    var turn = ++_turns[place];
                    Volatile.Write(ref _contexts[place], this);
                    _handle = ((nint)turn << PlaceBits) | (nint)(place + 1);
                }

                return _handle;
            }
        }
    }

    /// <summary>Gives the context a handle stands for.</summary>
    /// <param name="handle">A value <see cref="Handle"/> gave.</param>
    /// <returns>The context.</returns>
    /// <exception cref="ArgumentException">The value is no handle, or the context it stood for has been disposed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranContext FromHandle(nint handle)
    {
        var contexts = Volatile.Read(ref _contexts);
        var place = (int)(handle & PlaceMask) - 1;
        if ((uint)place < (uint)contexts.Length && contexts[place] is { } context && context._handle == handle)
        {
            return context;
        }

        throw new ArgumentException("The value is not the handle of a context that is still in use.", nameof(handle));
    }

    /// <summary>
    /// Gives the program's library of a class where the context has made
    /// one, and makes none.
    /// </summary>
    /// <remarks>
    /// The context knows the libraries its <see cref="GetOrCreate{T}"/> made and
    /// no other: one made by its constructor is its maker's alone. So this
    /// also tells whether a library at hand is the program's, by comparing
    /// the two.
    /// </remarks>
    /// <typeparam name="T">The library's class.</typeparam>
    /// <param name="library">Is set to the library, or to <see langword="null"/> where the context has made none of the class.</param>
    /// <returns>Whether the context has made a library of the class.</returns>
    public bool TryGet<T>([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? library)
        where T : class, IFortranLibrary<T>
    {
        var libraries = _libraries;
        var place = Place<T>.Index;
        library = (uint)place < (uint)libraries.Length ? Unsafe.As<T>(libraries[place]) : null;
        return library is not null;
    }

    /// <summary>
    /// Gives the program's library of a class, making it the first time it
    /// is asked for. A context has one library of each class, as a FORTRAN
    /// program is linked with each of its libraries once.
    /// </summary>
    /// <remarks>
    /// It is asked for by its type as a service is asked of a container,
    /// and is to the context what a singleton is to one: made once, on
    /// first use, with the libraries it calls into, which are asked for
    /// the same way, and the same from then on. It differs in that nothing
    /// is registered beforehand. A library made by its constructor is not
    /// known here, and asking for one of its class makes another.
    /// </remarks>
    /// <typeparam name="T">The library's class.</typeparam>
    /// <returns>The library.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T GetOrCreate<T>()
        where T : class, IFortranLibrary<T>
    {
        var libraries = _libraries;
        var place = Place<T>.Index;
        if ((uint)place < (uint)libraries.Length && libraries[place] is { } library)
        {
            // Only Make stores at this place, and only a T.
            return Unsafe.As<T>(library);
        }

        return Make<T>();
    }

    /// <summary>Closes the program's files and frees the memory its libraries keep. None of them may be used afterwards.</summary>
    /// <remarks>
    /// What the context was given is left as it is, its
    /// <see cref="FortranIO"/> and the heap its memory came from: each is
    /// its maker's, and may serve other contexts still. An exception from
    /// closing a file, a handler's of <see cref="FortranIOContext.FileClosing"/>
    /// say, comes out when every file is closed and the memory given back.
    /// </remarks>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        if (_handle != 0)
        {
            lock (Registry)
            {
                Volatile.Write(ref _contexts[(int)(_handle & PlaceMask) - 1], null);
            }
        }

        // The memory is given back whatever closing a file throws, a
        // handler of the host's say: nothing gives it back afterwards.
        try
        {
            IO.Dispose();
        }
        finally
        {
            StateMemory.Dispose();
            StaticLayoutArena.Dispose();
            DynamicLayoutArena.Dispose();
            Heap.Dispose();
            Array.Clear(_libraries);
        }
    }

    // Two names of one system, as .NET takes them: compared without regard
    // to case, and macOS by either of the two names .NET's own test accepts
    // for it. Nothing else is taken as another name of a system; .NET's
    // set of systems is open, and a list kept here would close it.
    private static bool IsSameOSPlatform(string? left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
        || (IsMacOSName(left) && IsMacOSName(right));

    private static bool IsMacOSName(string? name) =>
        string.Equals(name, "macos", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "osx", StringComparison.OrdinalIgnoreCase);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private T Make<T>()
        where T : class, IFortranLibrary<T>
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        // The library is made with those it calls into, each asked of
        // this context in turn, and is the program's from here on.
        var made = T.Create(this);
        var place = Place<T>.Index;
        if (place >= _libraries.Length)
        {
            Array.Resize(ref _libraries, Math.Max(place + 1, _libraries.Length * 2));
        }

        _libraries[place] = made;
        return made;
    }

    // The place of one class of library in every context's list.
    private static class Place<T>
    {
        public static readonly int Index = Interlocked.Increment(ref _places) - 1;
    }
}
