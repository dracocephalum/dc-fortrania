// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// What a provider is asked: which file, by which statement of which
/// program. One is made for every <c>OPEN</c>, every <c>INQUIRE</c> by file
/// and every <c>CLOSE</c> that deletes, and handed by reference to each
/// provider that is asked about it, so that a provider can answer by
/// anything it holds and no statement allocates for it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Status"/>, <see cref="AccessMethod"/>, <see cref="Form"/> and
/// <see cref="RecordLength"/> are what an <c>OPEN</c> said. An
/// <c>INQUIRE</c> says none of them and leaves each as it is made; a
/// <c>CLOSE</c> that deletes gives the access, form and record length the
/// unit was opened with.
/// </para>
/// <para>
/// The runtime reads none of it back and decides nothing by it. A provider
/// that passes a changed request on to another makes the change with a
/// <see langword="with"/> expression.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
readonly struct FortranFileRequest
{
    private readonly string? _name;

    /// <summary>Gets the input and output of the program the statement is run for.</summary>
    public required FortranIOContext IO { get; init; }

    /// <summary>
    /// Gets the context the statement is run for, which is what tells one
    /// running program from another: its name and what else its host gave
    /// it. It is <see langword="null"/> only where a
    /// <see cref="FortranIOContext"/> was made by itself, with no context.
    /// </summary>
    public FortranContext? Context => IO.Context;

    /// <summary>Gets the tag of the context the statement is run for, which the rules may take files by; none where it has none.</summary>
    public string? Tag => IO.Tag;

    /// <summary>Gets the program unit the statement is in, which is the same for every context.</summary>
    public required FortranProgramUnit ProgramUnit { get; init; }

    /// <summary>Gets the number of the unit the statement names; <see langword="null"/> for an <c>INQUIRE</c> by file, which names none.</summary>
    public int? Unit { get; init; }

    /// <summary>
    /// Gets the file's name as the program gave it, without trailing
    /// blanks; empty for a scratch file. An <c>OPEN</c> that names no file
    /// and is no scratch file has the reference compiler's name for it,
    /// <c>fort.</c> and the unit number.
    /// </summary>
    public string Name
    {
        get => _name ?? string.Empty;
        init => _name = value;
    }

    /// <summary>
    /// Gets a value indicating whether no <c>OPEN</c> asked for the file:
    /// a statement read or wrote a unit that was not connected, and the
    /// context connects such a unit, to a file whose name it made from
    /// <see cref="FortranContextOptions.ImplicitOpenFileNameTemplate"/>.
    /// </summary>
    public bool IsImplicit { get; init; }

    /// <summary>Gets whether the file has to be there already, as the <c>OPEN</c> said.</summary>
    public FortranFileStatus Status { get; init; }

    /// <summary>Gets how the unit's records are to be reached.</summary>
    public FortranFileAccessMethod AccessMethod { get; init; }

    /// <summary>Gets whether the unit's records are text or bytes.</summary>
    public FortranFileForm Form { get; init; }

    /// <summary>Gets the bytes in a record where access is direct; zero where it is sequential.</summary>
    public int RecordLength { get; init; }

    /// <summary>Gets how the characters of a formatted file are held in its bytes.</summary>
    public FortranFileEncoding Encoding { get; init; }

    /// <summary>Gets which of the units a program starts with the request is for; none where it is for a file.</summary>
    public FortranStandardUnit StandardUnit { get; init; }

    /// <summary>
    /// Gets how the file is treated, as the <see cref="FortranIO"/> worked
    /// it out from its rules and options before the request was handed to
    /// a provider.
    /// </summary>
    internal FortranFileTreatment Treatment { get; init; }

    /// <summary>
    /// Gets the byte order the statement asked for by <c>CONVERT=</c>;
    /// <see cref="FortranByteOrder.Default"/> where it asked for none. The
    /// file a provider gives may say another, and is then believed.
    /// </summary>
    public FortranByteOrder ByteOrder { get; init; }
}
