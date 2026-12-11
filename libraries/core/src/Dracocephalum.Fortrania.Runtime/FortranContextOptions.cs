// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a context is made with: everything a host decides for a program.
/// Left as it is made, it gives a program nothing but files on disk, which
/// is how a library hosted in another program is to start.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed class FortranContextOptions
{
    /// <summary>How many calls through a procedure argument may run one inside another, unless a host says otherwise.</summary>
    public const int DefaultCallbackDepth = 16;

    /// <summary>
    /// Gets what a FORTRAN program run on its own has: the console for its
    /// screen and keyboard, the process's command line for its own, and
    /// leave to run commands.
    /// </summary>
    public static FortranContextOptions Standalone => new()
    {
        UsesConsole = true,
        CommandLine = Environment.GetCommandLineArgs(),
        AllowsCommands = true,
        ImplicitOpenFileNameTemplate = "fort.{unit}",
    };

    /// <summary>
    /// Gets or sets the name of the file a unit is connected to when a
    /// statement reads or writes it in sequence and no <c>OPEN</c>
    /// connected it, with <c>{unit}</c> where the unit's number goes:
    /// <c>fort.{unit}</c> is the name compilers give such a file. Left
    /// <see langword="null"/>, such a statement fails, and a library
    /// leaves no file where nobody asked for one.
    /// </summary>
    /// <remarks>
    /// <c>{unit:000}</c> writes the number with a format of the
    /// platform's, and <c>{env:NAME}</c> is the value an environment
    /// variable has when the context is made. The unit is connected as an
    /// <c>OPEN</c> that names the file would connect it, for formatted or
    /// unformatted transfer as the statement is, and what the name stands
    /// for is the <see cref="FortranIO"/>'s to say, as for any file: a
    /// rule may take such a file by <see cref="FortranFileRule.IsImplicit"/>.
    /// </remarks>
    public string? ImplicitOpenFileNameTemplate { get; set; }

    /// <summary>
    /// Gets or sets a name for the context, by which a host's code tells
    /// one running program from another: a provider is handed the context
    /// with every request for a file.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the context's tag, which the rules of its
    /// <see cref="FortranIO"/> may take files by, <see cref="FortranFileRule.Tags"/>,
    /// so that contexts given one <see cref="FortranIO"/> are treated as
    /// groups; none unless set, which a rule that names tags never takes.
    /// </summary>
    public string? Tag { get; set; }

    /// <summary>
    /// Gets what else a host gives the context to be told apart by, each
    /// under a name of the host's choosing. The context takes a copy when
    /// it is made, so what is changed here afterwards changes no context.
    /// </summary>
    public IDictionary<string, object?> Properties { get; } = new Dictionary<string, object?>(StringComparer.Ordinal);

    /// <summary>Gets or sets a value indicating whether units 6, 0 and 5 are the console's output, error output and input.</summary>
    public bool UsesConsole { get; set; }

    /// <summary>Gets or sets the program's command line: its own name first, then its arguments.</summary>
    public IReadOnlyList<string> CommandLine { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether the program may have the operating system run a command.</summary>
    public bool AllowsCommands { get; set; }

    /// <summary>Gets or sets where the program's date and time come from; the system's clock when left <see langword="null"/>.</summary>
    public TimeProvider? Clock { get; set; }

    /// <summary>Gets or sets the number of bytes the unit of <c>RECL</c> stands for in unformatted direct access; one unless set.</summary>
    public int RecordLengthUnit { get; set; } = 1;

    /// <summary>
    /// Gets or sets the order the program's unformatted files hold the
    /// bytes of their numbers in, where neither a file nor its
    /// <c>OPEN</c> says one. Left <see cref="FortranByteOrder.Default"/>,
    /// it is what the context's <see cref="FortranIO.ByteOrder"/> says,
    /// and the machine's where that says none.
    /// </summary>
    public FortranByteOrder ByteOrder { get; set; }

    /// <summary>
    /// Gets or sets what ends a record written as text. Left
    /// <see langword="null"/>, it is the line ending of the operating system
    /// the program takes itself to be on, <see cref="OSPlatform"/>: a
    /// carriage return and a line feed on Windows, a line feed elsewhere.
    /// </summary>
    public string? NewLine { get; set; }

    /// <summary>
    /// Gets or sets the operating system the program takes itself to be on:
    /// which variant runs of a procedure translated in several, one for
    /// each platform, and what ends a record unless <see cref="NewLine"/>
    /// says. Left <see langword="null"/>, it is the machine's.
    /// </summary>
    /// <remarks>
    /// It is matched to the name a variant was translated for by that name
    /// alone, without regard to case, <c>macos</c> and <c>osx</c> being
    /// one; it is kept as it is given. Where it is left unset, .NET's own
    /// <see cref="OperatingSystem.IsOSPlatform(string)"/> answers, which
    /// knows the families of systems too: on Mac Catalyst, <c>ios</c>
    /// holds as well.
    /// </remarks>
    public OSPlatform? OSPlatform { get; set; }

    /// <summary>
    /// Gets or sets where the program's procedures keep their working
    /// buffers of a size known when translating. Left as it is, each
    /// library keeps them where it was translated to, and one that serves
    /// both on the stack. A library translated for one place alone refuses
    /// a context that asks for the other. It says nothing of the buffers
    /// sized as a call begins: <see cref="AutomaticBufferPlacement"/>.
    /// </summary>
    public BufferPlacement LocalBufferPlacement { get; set; }

    /// <summary>
    /// Gets or sets where the program's procedures keep the buffers whose
    /// size a call works out as it begins: a local array sized by an
    /// argument. Left as it is, one that fits what the call may still
    /// take of the stack is there and the others in the context's arena
    /// of frames. It is set apart from
    /// <see cref="LocalBufferPlacement"/> and does not follow it: a
    /// context that is to keep everything on the stack, or nothing, sets
    /// both.
    /// </summary>
    public BufferPlacement AutomaticBufferPlacement { get; set; }

    /// <summary>
    /// Gets or sets how many calls through a procedure argument may run one
    /// inside another: a search that calls a function it was given, which
    /// starts a search that calls one it was given. Each opens a copy of the
    /// arena of its own, made the first time that depth is reached where
    /// buffers are kept in the arena, so the limit is on memory and on a
    /// program that never stops calling back. It is the host's to raise.
    /// </summary>
    public int CallbackDepth { get; set; } = DefaultCallbackDepth;
}
