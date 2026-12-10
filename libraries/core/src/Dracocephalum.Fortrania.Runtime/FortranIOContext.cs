// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The input and output of one instance of a translated library: its
/// units, and the files connected to them. Every input and output statement
/// of the FORTRAN is a call here, and nothing outside knows what is behind
/// a unit.
/// </summary>
/// <remarks>
/// <para>
/// A statement that fails gives a status that is not zero, which the
/// translated code stores where <c>IOSTAT</c> says or hands to
/// <see cref="Require"/>. The values are the reference compiler's: the
/// operating system's error number where the system refused, 2 for a file
/// that is not there, 13 for one that may not be used so, 17 for one that
/// is there and must not be; and the compiler library's own from 5001 on.
/// </para>
/// <para>
/// Like the rest of an instance it serves one caller at a time.
/// </para>
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class FortranIOContext : IDisposable
{
    // The operating system's numbers, which are the same wherever .NET runs
    // for these three.
    private const int NoSuchFile = 2;
    private const int NotPermitted = 13;
    private const int FileExists = 17;
    private const int NoSpace = 28;
    private const int SystemFailure = 5;

    // The reference compiler library's numbers.
    private const int OptionConflict = 5001;
    private const int BadOption = 5002;
    private const int MissingOption = 5003;
    private const int RecordOverrun = 5015;
    private const int ShortRecord = 5016;

    private const int FastUnits = 128;

    private static readonly FortranByteOrder MachineOrder = BitConverter.IsLittleEndian ? FortranByteOrder.LittleEndian : FortranByteOrder.BigEndian;

    // What a file name stands for where the context's own FortranIO does
    // not say, which other contexts may share.
    private readonly IFortranIO _io;

    // The units a program is most likely to use are found without a
    // dictionary; any other number is as good a unit, and only slower.
    private readonly Unit?[] _fast = new Unit?[FastUnits];
    private readonly Dictionary<int, Unit> _others = new();

    // The units a program starts with: standard error, input and output.
    private readonly HashSet<int> _standard = new() { 0, 5, 6 };

    // What each of the three is while no file is opened on it, made when
    // the unit is first used, and what it was made from: the writer or
    // reader the host set here, or the providers. They lie in the order of
    // FortranStandardUnit, without its None.
    private readonly Unit?[] _standardUnits = new Unit?[3];
    private readonly object?[] _standardSources = new object?[3];

    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="FortranIOContext"/> class.</summary>
    /// <param name="io">What decides what a file name stands for, which other contexts may have been given too; its maker's to dispose.</param>
    internal FortranIOContext(IFortranIO io)
    {
        ArgumentNullException.ThrowIfNull(io);
        _io = io;
    }

    // The FortranIO this context was made with, and the connections it
    // keeps for this context: the FortranIO's own to read and set, so
    // that it finds them without looking them up.
    internal IFortranIO Shared => _io;

    internal FortranIO.UnitList? Connections { get; set; }

    /// <summary>
    /// Gets the context this is the input and output of;
    /// <see langword="null"/> where it was made by itself, with none.
    /// </summary>
    public FortranContext? Context { get; internal set; }

    /// <summary>
    /// Gets or sets a <see cref="FortranIO"/> of this context's own, which
    /// an <c>OPEN</c> and an <c>INQUIRE</c> by file ask before the shared
    /// one; none unless set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It takes what its rules give a provider, and leaves the rest to the
    /// shared one: all of it, where it has a default provider, and only
    /// what a rule takes where it has none,
    /// <see cref="FortranIOOptions.DefaultProvider"/>. The screen and the
    /// keyboard are the shared one's. It is how a host names a stream or
    /// bytes for one context alone: mounted in a provider of this one's,
    /// <see cref="StreamFileProvider"/> or <see cref="MemoryFileProvider"/>.
    /// </para>
    /// <para>
    /// Setting it says where the next <c>OPEN</c> goes, and nothing more: a
    /// unit keeps the <see cref="FortranIO"/> that opened its file, and is
    /// read, written, closed and deleted through it after this is set to
    /// another or to none. One may be the own of any number of contexts at
    /// once, as the shared one is. Whoever sets it owns it, and disposes it
    /// after the contexts that had units of it; one disposed under a unit
    /// still open fails that unit's next statement with a status.
    /// </para>
    /// </remarks>
    public IFortranIO? Local { get; set; }

    /// <summary>
    /// Gets the tag the rules of the <see cref="FortranIO"/> take this
    /// context's files by, <see cref="FortranFileRule.Tags"/>; none unless
    /// given when it is made.
    /// </summary>
    public string? Tag { get; init; }

    /// <summary>
    /// Gets or sets the number of bytes the unit of <c>RECL</c> stands for
    /// in a file opened for unformatted direct access. The language leaves
    /// it to the compiler: the reference compiler counts bytes, which is
    /// the default, and others count words of four.
    /// </summary>
    public int RecordLengthUnit { get; set; } = 1;

    /// <summary>
    /// Gets or sets the order unformatted files hold the bytes of their
    /// numbers in, where neither a file nor its <c>OPEN</c> says one. Left
    /// <see cref="FortranByteOrder.Default"/>, it is what the shared
    /// <see cref="FortranIO"/> says, and the machine's where that says
    /// none. It is read when a file is opened, and a unit keeps what it
    /// was opened with.
    /// </summary>
    public FortranByteOrder ByteOrder { get; set; }

    /// <summary>Gets what went wrong in the last statement that failed, in words; <see langword="null"/> before any has.</summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Gets the program unit of the statement being carried out, or of the
    /// last one that was; <see langword="null"/> before any. A statement
    /// on a character variable, which reaches no file, leaves it as it is.
    /// </summary>
    /// <remarks>
    /// It is for whoever a statement reaches outside the runtime, a file
    /// say, to learn where the request came from. The runtime itself reads
    /// it nowhere and decides nothing by it.
    /// </remarks>
    public FortranProgramUnit? CurrentProgramUnit { get; private set; }

    /// <summary>
    /// Is raised when a unit is closed, before its file is: by a
    /// <c>CLOSE</c>, by an <c>OPEN</c> that connects the unit to another
    /// file, and for every unit still connected when the context is
    /// disposed. The screen and the keyboard are not told of.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is for a host that takes what a program left in a file at the
    /// moment the program is done with it: to save it, send it on, or
    /// note that it was written. That is the last moment for a file whose
    /// provider lets go of it when it is closed, a scratch file and what a
    /// program wrote under <see cref="FortranFileAccess.CopyOnWrite"/> among
    /// them.
    /// </para>
    /// <para>
    /// A handler is called on the program's thread, inside the statement,
    /// and the program waits for it. It is not to use this context's
    /// units meanwhile. An exception it throws comes out of the call into
    /// the program, and is no status of the statement; the file is closed
    /// all the same. With no handler a <c>CLOSE</c> costs one test more.
    /// </para>
    /// </remarks>
    public event FortranFileClosingHandler? FileClosing;

    /// <summary>
    /// Gets the unit number of the statement being carried out, or of the
    /// last one that was; -1 before any, and for an <c>INQUIRE</c> by file,
    /// which names none. Like <see cref="CurrentProgramUnit"/> it is for
    /// whoever the statement reaches, and a statement on a character
    /// variable leaves it as it is.
    /// </summary>
    public int CurrentUnit { get; private set; } = -1;

    // The name of the file of a unit that a statement uses and no OPEN
    // connected, which the context's options gave; none where such a
    // statement fails.
    internal FortranFileNameTemplate? ImplicitOpenFileNameTemplate { get; set; }

    /// <summary>
    /// Gets the number of the record the statement being carried out names
    /// by <c>REC</c>, or the last one that was; zero for a statement that
    /// names none. Records are counted from one.
    /// </summary>
    public int CurrentRecord { get; private set; }

    /// <summary><c>OPEN</c>: connects a unit to a file. A specifier that is left out is passed as empty.</summary>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    /// <param name="file">The file's name; trailing blanks do not count.</param>
    /// <param name="status"><c>OLD</c>, <c>NEW</c>, <c>SCRATCH</c>, <c>REPLACE</c> or <c>UNKNOWN</c>, the default.</param>
    /// <param name="access"><c>SEQUENTIAL</c>, the default, or <c>DIRECT</c>.</param>
    /// <param name="form"><c>FORMATTED</c> or <c>UNFORMATTED</c>; by default the first for sequential access and the second for direct.</param>
    /// <param name="recl">The length of a record, which direct access has to give.</param>
    /// <param name="convert">
    /// The byte order of an unformatted file, an extension the reference
    /// compiler shares with others: <c>NATIVE</c>, <c>SWAP</c>,
    /// <c>LITTLE_ENDIAN</c> or <c>BIG_ENDIAN</c>. Left out, the context
    /// decides. It says nothing to a unit that is connected already.
    /// </param>
    /// <param name="blank">How a blank in a number read from the unit counts: <c>NULL</c>, the default, for nothing, or <c>ZERO</c> for a zero.</param>
    /// <returns>Zero, or what went wrong.</returns>
    public int Open(
        FortranProgramUnit programUnit,
        int unit,
        ReadOnlySpan<byte> file = default,
        ReadOnlySpan<byte> status = default,
        ReadOnlySpan<byte> access = default,
        ReadOnlySpan<byte> form = default,
        int? recl = null,
        ReadOnlySpan<byte> convert = default,
        ReadOnlySpan<byte> blank = default) =>
        Open(programUnit, unit, file, status, access, form, recl, convert, blank, isImplicit: false);

    // Connects a unit that a statement reads or writes in sequence and no
    // OPEN connected, where the context was given a name for such files:
    // as an OPEN that names the file would, for the kind of transfer the
    // statement is. It gives the status of that OPEN, zero where the unit
    // is now connected, and nothing where the context has no such name
    // and the unit stays as it was.
    private int? OpenImplicitly(FortranProgramUnit programUnit, int unit, bool isFormatted)
    {
        if (ImplicitOpenFileNameTemplate is not { } template || unit < 0)
        {
            return null;
        }

        var name = Encoding.UTF8.GetBytes(template.GetName(unit));
        return Open(programUnit, unit, name, default, default, isFormatted ? "FORMATTED"u8 : "UNFORMATTED"u8, null, default, default, isImplicit: true);
    }

    private int Open(
        FortranProgramUnit programUnit,
        int unit,
        ReadOnlySpan<byte> file,
        ReadOnlySpan<byte> status,
        ReadOnlySpan<byte> access,
        ReadOnlySpan<byte> form,
        int? recl,
        ReadOnlySpan<byte> convert,
        ReadOnlySpan<byte> blank,
        bool isImplicit)
    {
        SetCurrent(programUnit, unit);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        if (unit < 0)
        {
            return Fail(BadOption, $"Unit {unit} cannot be opened: a unit number is not negative.");
        }

        var name = ToName(file);
        FortranFileStatus? wanted = Keyword(status) switch
        {
            "" or "UNKNOWN" => FortranFileStatus.Unknown,
            "OLD" => FortranFileStatus.Old,
            "NEW" => FortranFileStatus.New,
            "REPLACE" => FortranFileStatus.Replace,
            "SCRATCH" => FortranFileStatus.Scratch,
            _ => null,
        };
        var isDirect = Keyword(access) switch
        {
            "" or "SEQUENTIAL" => false,
            "DIRECT" => true,
            _ => (bool?)null,
        };
        var isFormatted = Keyword(form) switch
        {
            "" => isDirect == false,
            "FORMATTED" => true,
            "UNFORMATTED" => false,
            _ => (bool?)null,
        };

        FortranByteOrder? said = Keyword(convert) switch
        {
            "" => FortranByteOrder.Default,
            "NATIVE" => MachineOrder,
            "SWAP" => MachineOrder == FortranByteOrder.LittleEndian ? FortranByteOrder.BigEndian : FortranByteOrder.LittleEndian,
            "LITTLE_ENDIAN" => FortranByteOrder.LittleEndian,
            "BIG_ENDIAN" => FortranByteOrder.BigEndian,
            _ => null,
        };

        var blanksAreZeros = Keyword(blank) switch
        {
            "" or "NULL" => false,
            "ZERO" => true,
            _ => (bool?)null,
        };

        if (isDirect is null || isFormatted is null || wanted is null || blanksAreZeros is null)
        {
            return Fail(BadOption, $"Unit {unit} cannot be opened: STATUS, ACCESS, FORM or BLANK has a value the language does not know.");
        }

        if (said is null)
        {
            return Fail(BadOption, $"Unit {unit} cannot be opened: CONVERT is NATIVE, SWAP, LITTLE_ENDIAN or BIG_ENDIAN.");
        }

        if (recl is <= 0)
        {
            return Fail(BadOption, $"Unit {unit} cannot be opened: RECL has to be positive.");
        }

        if (isDirect.Value && recl is null)
        {
            return Fail(MissingOption, $"Unit {unit} cannot be opened: direct access needs RECL.");
        }

        var isScratch = wanted == FortranFileStatus.Scratch;
        if (isScratch && name.Length > 0)
        {
            return Fail(BadOption, $"Unit {unit} cannot be opened: a scratch file has no name.");
        }

        var length = isDirect.Value ? (isFormatted.Value ? recl!.Value : checked(recl!.Value * RecordLengthUnit)) : 0;

        // A unit that is connected stays so when the statement names no
        // file or the same one, and then nothing about the connection may
        // change. Any other file takes the unit over.
        var connected = Find(unit);
        var changes = connected is not null
            && (wanted is FortranFileStatus.Scratch or FortranFileStatus.New or FortranFileStatus.Replace
                || (!access.IsEmpty && isDirect.Value != connected.IsDirect)
                || (!form.IsEmpty && isFormatted.Value != connected.IsFormatted)
                || (isDirect.Value && recl is not null && length != connected.RecordLength));
        if (connected is not null && name.Length == 0)
        {
            return changes ? Fail(BadOption, $"Unit {unit} is connected already, and what OPEN asks would change the connection.") : 0;
        }

        if (!isScratch && name.Length == 0)
        {
            // The reference compiler's name for a file that is given none.
            name = "fort." + unit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var request = new FortranFileRequest
        {
            IO = this,
            ProgramUnit = programUnit,
            Unit = unit,
            Name = name,
            Status = wanted.Value,
            AccessMethod = isDirect.Value ? FortranFileAccessMethod.Direct : FortranFileAccessMethod.Sequential,
            Form = isFormatted.Value ? FortranFileForm.Formatted : FortranFileForm.Unformatted,
            RecordLength = length,
            ByteOrder = said.Value,
            IsImplicit = isImplicit,
        };

        // The context's own input and output, and then the shared one,
        // says once what the name stands for, and that answers everything
        // about the file. It is the unit's once the file is open, and is
        // disposed here where it is not, its file with it.
        IFortranFileConnection? connection = null;
        var isConnected = false;
        FortranFile opened;
        try
        {
            var isTaken = TryResolve(in request, out connection);
            if (connected is not null)
            {
                if (!connected.IsScratch && connection is not null && connected.Connection is { } has && has.IsEquivalentTo(connection))
                {
                    return changes ? Fail(BadOption, $"Unit {unit} is connected already, and what OPEN asks would change the connection.") : 0;
                }

                Disconnect(connected, delete: connected.IsScratch, programUnit);
            }

            RemoveStandard(unit);

            if (!isTaken || connection is null)
            {
                return Fail(NoSuchFile, isScratch ? "No provider gives a scratch file." : $"No provider takes the file {name}.");
            }

            if (wanted is FortranFileStatus.Old or FortranFileStatus.New)
            {
                var exists = connection.Exists();
                if (wanted == FortranFileStatus.Old && !exists)
                {
                    return Fail(NoSuchFile, $"The file {name} does not exist.");
                }

                if (wanted == FortranFileStatus.New && exists)
                {
                    return Fail(FileExists, $"The file {name} exists, and was to be opened as new.");
                }
            }

            opened = connection.Open();
            if (!opened.CanSeek && (isDirect.Value || !isFormatted.Value))
            {
                return Fail(OptionConflict, $"The file {name} takes bytes only in the order they come, and cannot be opened for direct access or unformatted.");
            }

            isConnected = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Fail(ToStatus(exception), $"The file {name} could not be opened: {exception.Message}");
        }
        finally
        {
            if (!isConnected)
            {
                connection?.Dispose();
            }
        }

        // The first that says an order decides: the file, the statement,
        // this context, the FortranIO it was opened through. Text has none
        // to turn round.
        var order = opened.ByteOrder;
        if (order == FortranByteOrder.Default)
        {
            order = said.Value;
        }

        if (order == FortranByteOrder.Default)
        {
            order = ByteOrder;
        }

        if (order == FortranByteOrder.Default)
        {
            order = connection.ByteOrder;
        }

        var swaps = !isFormatted.Value && order != FortranByteOrder.Default && order != MachineOrder;
        Connect(new Unit(unit, opened, connection, name, isDirect.Value, isFormatted.Value, isScratch, length) { Swaps = swaps, BlanksAreZeros = blanksAreZeros.Value });
        return 0;
    }

    /// <summary><c>CLOSE</c>: ends a unit's connection. A unit that is not connected is closed already.</summary>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    /// <param name="status"><c>KEEP</c> or <c>DELETE</c>; by default a scratch file is deleted and any other kept.</param>
    /// <returns>Zero, or what went wrong.</returns>
    public int Close(FortranProgramUnit programUnit, int unit, ReadOnlySpan<byte> status = default)
    {
        SetCurrent(programUnit, unit);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        var wanted = Keyword(status);
        if (wanted is not ("" or "KEEP" or "DELETE"))
        {
            return Fail(BadOption, $"Unit {unit} cannot be closed: STATUS has a value the language does not know.");
        }

        RemoveStandard(unit);
        if (Find(unit) is not { } connected)
        {
            return 0;
        }

        if (connected.IsScratch && wanted == "KEEP")
        {
            return Fail(BadOption, $"Unit {unit} is a scratch file, which cannot be kept.");
        }

        try
        {
            Disconnect(connected, delete: connected.IsScratch || wanted == "DELETE", programUnit);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Fail(ToStatus(exception), $"Unit {unit} could not be closed: {exception.Message}");
        }

        return 0;
    }

    /// <summary><c>INQUIRE</c> by file. An answer that is not asked for is passed as <see langword="null"/>.</summary>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="file">The file's name; trailing blanks do not count.</param>
    /// <param name="exist">Is set to whether the file exists, as a logical value.</param>
    /// <param name="opened">Is set to whether the file is connected to a unit, as a logical value.</param>
    /// <param name="number">Is set to the unit the file is connected to, or to -1.</param>
    /// <param name="name">Is set to the file's name, followed by blanks.</param>
    /// <param name="nameLength">The length of <paramref name="name"/>.</param>
    /// <param name="named">Is set to true, as a logical value: a file inquired about by name has one.</param>
    /// <param name="access">Is set to <c>SEQUENTIAL</c> or <c>DIRECT</c>, as the unit is connected, or to <c>UNDEFINED</c> where there is no connection. This and the answers after it are text followed by blanks, each with its length.</param>
    /// <param name="accessLength">The length of <paramref name="access"/>.</param>
    /// <param name="sequential">Is set to whether the connection is for access in sequence, <c>YES</c> or <c>NO</c>, or to <c>UNKNOWN</c> where there is no connection.</param>
    /// <param name="sequentialLength">The length of <paramref name="sequential"/>.</param>
    /// <param name="direct">Is set to whether it is for direct access, <c>YES</c> or <c>NO</c>, or to <c>UNKNOWN</c> where there is no connection.</param>
    /// <param name="directLength">The length of <paramref name="direct"/>.</param>
    /// <param name="form">Is set to <c>FORMATTED</c> or <c>UNFORMATTED</c>, or to <c>UNDEFINED</c> where there is no connection.</param>
    /// <param name="formLength">The length of <paramref name="form"/>.</param>
    /// <param name="formatted">Is set to whether it is for formatted input and output, <c>YES</c> or <c>NO</c>, or to <c>UNKNOWN</c> where there is no connection.</param>
    /// <param name="formattedLength">The length of <paramref name="formatted"/>.</param>
    /// <param name="unformatted">Is set to whether it is for unformatted input and output, <c>YES</c> or <c>NO</c>, or to <c>UNKNOWN</c> where there is no connection.</param>
    /// <param name="unformattedLength">The length of <paramref name="unformatted"/>.</param>
    /// <param name="blank">Is set to <c>NULL</c> or <c>ZERO</c>, as a blank in a number read counts, or to <c>UNDEFINED</c> where the connection is not for formatted input and output.</param>
    /// <param name="blankLength">The length of <paramref name="blank"/>.</param>
    /// <param name="recl">Is set to the length of a record for direct access, to the largest number for access in sequence, which has no limit here, and to -1 where there is no connection.</param>
    /// <param name="nextRecord">Is set to the number after that of the last record read or written by direct access, one where none was, and to zero for any other connection or none.</param>
    /// <returns>Zero, or what went wrong.</returns>
    public int InquireFile(
        FortranProgramUnit programUnit,
        ReadOnlySpan<byte> file,
        int* exist = null,
        int* opened = null,
        int* number = null,
        byte* name = null,
        int nameLength = 0,
        int* named = null,
        byte* access = null,
        int accessLength = 0,
        byte* sequential = null,
        int sequentialLength = 0,
        byte* direct = null,
        int directLength = 0,
        byte* form = null,
        int formLength = 0,
        byte* formatted = null,
        int formattedLength = 0,
        byte* unformatted = null,
        int unformattedLength = 0,
        byte* blank = null,
        int blankLength = 0,
        int* recl = null,
        int* nextRecord = null)
    {
        SetCurrent(programUnit, unit: -1);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        var asked = ToName(file);
        Unit? connected = null;
        var exists = false;

        try
        {
            if (asked.Length > 0)
            {
                var request = new FortranFileRequest { IO = this, ProgramUnit = programUnit, Name = asked };
                if (TryResolve(in request, out var connection))
                {
                    // Asked of the file as the rule that takes it holds
                    // it, which may have one of its own a program made.
                    try
                    {
                        connected = FindByConnection(connection);
                        exists = connected is not null || connection.Exists();
                    }
                    finally
                    {
                        connection.Dispose();
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Fail(ToStatus(exception), $"The file {asked} could not be inquired about: {exception.Message}");
        }

        Set(exist, exists);
        Set(opened, connected is not null);
        Set(number, connected?.Number ?? -1);
        Set(named, true);
        SetText(name, nameLength, asked);
        SetText(access, accessLength, connected is null ? "UNDEFINED" : connected.IsDirect ? "DIRECT" : "SEQUENTIAL");
        SetText(sequential, sequentialLength, ToAnswer(connected is null ? null : !connected.IsDirect));
        SetText(direct, directLength, ToAnswer(connected?.IsDirect));
        SetText(form, formLength, connected is null ? "UNDEFINED" : connected.IsFormatted ? "FORMATTED" : "UNFORMATTED");
        SetText(formatted, formattedLength, ToAnswer(connected?.IsFormatted));
        SetText(unformatted, unformattedLength, ToAnswer(connected is null ? null : !connected.IsFormatted));
        SetText(blank, blankLength, connected is not { IsFormatted: true } ? "UNDEFINED" : connected.BlanksAreZeros ? "ZERO" : "NULL");
        Set(recl, connected is null ? -1 : !connected.IsDirect ? int.MaxValue : connected.IsFormatted ? connected.RecordLength : connected.RecordLength / RecordLengthUnit);
        Set(nextRecord, connected is { IsDirect: true } ? connected.NextRecord : 0);
        return 0;
    }

    /// <summary><c>INQUIRE</c> by unit. An answer that is not asked for is passed as <see langword="null"/>.</summary>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    /// <param name="exist">Is set to whether there is such a unit, as a logical value: any number that is not negative is one.</param>
    /// <param name="opened">Is set to whether the unit is connected, as a logical value.</param>
    /// <param name="number">Is set to the unit's number when it is connected, and to -1 otherwise.</param>
    /// <param name="name">Is set to the name of the file the unit is connected to, followed by blanks; left alone when there is none.</param>
    /// <param name="nameLength">The length of <paramref name="name"/>.</param>
    /// <param name="named">Is set to whether that file has a name, as a logical value.</param>
    /// <param name="access">Is set to <c>SEQUENTIAL</c> or <c>DIRECT</c>, as the unit is connected, or to <c>UNDEFINED</c> where there is no connection. This and the answers after it are text followed by blanks, each with its length.</param>
    /// <param name="accessLength">The length of <paramref name="access"/>.</param>
    /// <param name="sequential">Is set to whether the connection is for access in sequence, <c>YES</c> or <c>NO</c>, or to <c>UNKNOWN</c> where there is no connection.</param>
    /// <param name="sequentialLength">The length of <paramref name="sequential"/>.</param>
    /// <param name="direct">Is set to whether it is for direct access, <c>YES</c> or <c>NO</c>, or to <c>UNKNOWN</c> where there is no connection.</param>
    /// <param name="directLength">The length of <paramref name="direct"/>.</param>
    /// <param name="form">Is set to <c>FORMATTED</c> or <c>UNFORMATTED</c>, or to <c>UNDEFINED</c> where there is no connection.</param>
    /// <param name="formLength">The length of <paramref name="form"/>.</param>
    /// <param name="formatted">Is set to whether it is for formatted input and output, <c>YES</c> or <c>NO</c>, or to <c>UNKNOWN</c> where there is no connection.</param>
    /// <param name="formattedLength">The length of <paramref name="formatted"/>.</param>
    /// <param name="unformatted">Is set to whether it is for unformatted input and output, <c>YES</c> or <c>NO</c>, or to <c>UNKNOWN</c> where there is no connection.</param>
    /// <param name="unformattedLength">The length of <paramref name="unformatted"/>.</param>
    /// <param name="blank">Is set to <c>NULL</c> or <c>ZERO</c>, as a blank in a number read counts, or to <c>UNDEFINED</c> where the connection is not for formatted input and output.</param>
    /// <param name="blankLength">The length of <paramref name="blank"/>.</param>
    /// <param name="recl">Is set to the length of a record for direct access, to the largest number for access in sequence, which has no limit here, and to -1 where there is no connection.</param>
    /// <param name="nextRecord">Is set to the number after that of the last record read or written by direct access, one where none was, and to zero for any other connection or none.</param>
    /// <returns>Zero, or what went wrong.</returns>
    public int InquireUnit(
        FortranProgramUnit programUnit,
        int unit,
        int* exist = null,
        int* opened = null,
        int* number = null,
        byte* name = null,
        int nameLength = 0,
        int* named = null,
        byte* access = null,
        int accessLength = 0,
        byte* sequential = null,
        int sequentialLength = 0,
        byte* direct = null,
        int directLength = 0,
        byte* form = null,
        int formLength = 0,
        byte* formatted = null,
        int formattedLength = 0,
        byte* unformatted = null,
        int unformattedLength = 0,
        byte* blank = null,
        int blankLength = 0,
        int* recl = null,
        int* nextRecord = null)
    {
        SetCurrent(programUnit, unit);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        Set(exist, unit >= 0);

        var connected = Find(unit);
        var standard = connected is null && _standard.Contains(unit)
            ? unit switch { 5 => "stdin", 6 => "stdout", _ => "stderr" }
            : null;
        var fileName = connected is { IsScratch: false } ? connected.Name : standard;

        Set(opened, connected is not null || standard is not null);
        Set(number, connected is not null || standard is not null ? unit : -1);
        Set(named, fileName is not null);
        if (fileName is not null)
        {
            SetText(name, nameLength, fileName);
        }

        // The screen and the keyboard are text in sequence.
        bool? isDirect = connected is not null ? connected.IsDirect : standard is not null ? false : null;
        bool? isFormatted = connected is not null ? connected.IsFormatted : standard is not null ? true : null;
        SetText(access, accessLength, isDirect is null ? "UNDEFINED" : isDirect.Value ? "DIRECT" : "SEQUENTIAL");
        SetText(sequential, sequentialLength, ToAnswer(!isDirect));
        SetText(direct, directLength, ToAnswer(isDirect));
        SetText(form, formLength, isFormatted is null ? "UNDEFINED" : isFormatted.Value ? "FORMATTED" : "UNFORMATTED");
        SetText(formatted, formattedLength, ToAnswer(isFormatted));
        SetText(unformatted, unformattedLength, ToAnswer(!isFormatted));
        SetText(blank, blankLength, isFormatted != true ? "UNDEFINED" : connected is { BlanksAreZeros: true } ? "ZERO" : "NULL");
        Set(recl, isDirect is null ? -1 : !isDirect.Value ? int.MaxValue : connected!.IsFormatted ? connected.RecordLength : connected.RecordLength / RecordLengthUnit);
        Set(nextRecord, connected is { IsDirect: true } ? connected.NextRecord : 0);
        return 0;
    }

    /// <summary>
    /// <c>ENDFILE</c>: makes the record before the unit's position the last
    /// of its file, and leaves the unit after the end, where a read finds
    /// the end of the file and <c>BACKSPACE</c> or <c>REWIND</c> leads back.
    /// </summary>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    /// <returns>Zero, or what went wrong.</returns>
    public int EndFile(FortranProgramUnit programUnit, int unit)
    {
        SetCurrent(programUnit, unit);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        if (Find(unit) is not { } connected)
        {
            if (OpenImplicitly(programUnit, unit, isFormatted: false) is not 0 and var failed)
            {
                return failed ?? Fail(NotConnected, $"Unit {unit} is not connected to a file, and cannot be given an end.");
            }

            connected = Find(unit)!;
        }

        if (connected.IsDirect)
        {
            return Fail(OptionConflict, $"Unit {unit} is opened for direct access, and a file of records by number has no end to write.");
        }

        if (!connected.CanSeek)
        {
            // A file that takes bytes in the order they come ends where
            // the last of them was written.
            return 0;
        }

        try
        {
            // What a write does: the record written becomes the last.
            connected.HasWritten = true;
            Settle(connected);
            connected.BufferCount = 0;
            connected.BufferStart = -1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Fail(ToStatus(exception), $"Unit {unit} could not be given an end: {exception.Message}");
        }

        connected.IsAtEnd = true;
        return 0;
    }

    /// <summary><c>REWIND</c>: moves a unit opened for sequential access back to its start. A unit that is not connected is left so.</summary>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    /// <returns>Zero, or what went wrong.</returns>
    public int Rewind(FortranProgramUnit programUnit, int unit)
    {
        SetCurrent(programUnit, unit);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        if (Find(unit) is not { } connected)
        {
            return 0;
        }

        if (connected.IsDirect)
        {
            return Fail(BadOption, $"Unit {unit} is opened for direct access and cannot be rewound.");
        }

        if (!connected.CanSeek)
        {
            // A file that takes bytes in the order they come has no start
            // to go back to, and is left where it is.
            return 0;
        }

        try
        {
            Settle(connected);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Fail(ToStatus(exception), $"Unit {unit} could not be rewound: {exception.Message}");
        }

        connected.Position = 0;
        connected.IsAtEnd = false;
        return 0;
    }

    /// <summary>
    /// Has the file of every connected unit, and of the screen, hand on what it still holds,
    /// <see cref="FortranFile.Flush"/>, so that whoever else reads those
    /// files sees what the program has written so far. It is a host's to
    /// call, between two calls into the program. FORTRAN 77 has no
    /// statement for it; a program asks for it by the call its compiler's
    /// library has, <c>CALL FLUSH</c>, which the context takes.
    /// </summary>
    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        foreach (var unit in _fast)
        {
            unit?.File.Flush();
        }

        foreach (var unit in _others.Values)
        {
            unit.File.Flush();
        }

        foreach (var unit in _standardUnits)
        {
            unit?.File.Flush();
        }
    }

    /// <summary>
    /// Has the file of one unit hand on what it still holds, so that
    /// whoever else reads the file sees what the program has written to it
    /// so far. A unit that is not connected has nothing to hand on.
    /// </summary>
    /// <param name="unit">The unit number.</param>
    /// <returns>Zero, or what went wrong.</returns>
    public int Flush(int unit)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        var connected = Find(unit);
        if (connected is null && _standard.Contains(unit))
        {
            // The screen or the keyboard, where the program has used it.
            connected = _standardUnits[unit switch { 5 => 0, 6 => 1, _ => 2 }];
        }

        try
        {
            connected?.File.Flush();
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Fail(ToStatus(exception), $"Unit {unit} could not be flushed: {exception.Message}");
        }
    }

    /// <summary>Does what FORTRAN does where a statement fails and has no <c>IOSTAT</c>: ends the program, here by throwing.</summary>
    /// <param name="status">What the statement gave.</param>
    /// <exception cref="FortranIOException"><paramref name="status"/> is not zero.</exception>
    public void Require(int status)
    {
        if (status != 0)
        {
            throw new FortranIOException(status, LastError ?? "An input or output statement failed.");
        }
    }

    /// <summary>Closes every unit. Scratch files are deleted.</summary>
    /// <remarks>
    /// Every unit is closed whatever one of them throws, a handler of
    /// <see cref="FileClosing"/> or a file that cannot write what it still
    /// held; the first such exception comes out when all are closed.
    /// </remarks>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        // Every unit is closed, whatever a host's handler does at one of
        // them; the first exception of a handler is thrown when all are.
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? thrown = null;
        foreach (var unit in _fast)
        {
            var failed = Release(unit);
            thrown ??= failed;
        }

        foreach (var unit in _others.Values)
        {
            var failed = Release(unit);
            thrown ??= failed;
        }

        Array.Clear(_fast);
        _others.Clear();
        for (var index = 0; index < _standardUnits.Length; index++)
        {
            ReleaseStandard(index);
        }

        thrown?.Throw();
    }

    // Closes a unit's file when the instance is disposed, where nothing
    // can be reported any more.
    private System.Runtime.ExceptionServices.ExceptionDispatchInfo? Release(Unit? unit)
    {
        if (unit is null)
        {
            return null;
        }

        try
        {
            Settle(unit);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ObjectDisposedException)
        {
            // The file keeps what follows the last record written.
        }

        System.Runtime.ExceptionServices.ExceptionDispatchInfo? thrown = null;
        try
        {
            OnFileClosing(unit, programUnit: null, isDeleting: false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            thrown = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
        }

        // A file that throws as it is closed is one unit fewer on it all
        // the same, and the units after it are closed as well.
        try
        {
            End(unit);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            thrown ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
        }

        return thrown;
    }

    // Ends a unit's having its file: through its connection, whose file
    // it is, and which lets go of it whatever disposing it throws; a
    // screen or keyboard that is a host's writer or reader has none, and
    // its file is disposed as it is.
    private static void End(Unit unit)
    {
        if (unit.Connection is { } connection)
        {
            connection.Dispose();
        }
        else
        {
            unit.File.Dispose();
        }
    }

    // Tells a host's handlers that a unit is closed, while its file can
    // still be read. One test where there is none.
    private void OnFileClosing(Unit unit, FortranProgramUnit? programUnit, bool isDeleting)
    {
        if (FileClosing is not { } handlers)
        {
            return;
        }

        var closing = new FortranFileClosing(this, programUnit, unit.Number, unit.IsScratch ? string.Empty : unit.Name, unit.IsScratch, isDeleting, unit.File);
        handlers(in closing);
    }

    private static string ToAnswer(bool? answer) => answer switch
    {
        true => "YES",
        false => "NO",
        null => "UNKNOWN",
    };

    private static void Set(int* answer, bool value)
    {
        if (answer != null)
        {
            *answer = value ? 1 : 0;
        }
    }

    private static void Set(int* answer, int value)
    {
        if (answer != null)
        {
            *answer = value;
        }
    }

    private static void SetText(byte* text, int length, string value)
    {
        if (text == null || length <= 0)
        {
            return;
        }

        var target = new Span<byte>(text, length);
        target.Fill((byte)' ');
        var bytes = Encoding.UTF8.GetBytes(value);
        bytes.AsSpan(0, Math.Min(bytes.Length, length)).CopyTo(target);
    }

    // A file name as text: the bytes are UTF-8, and trailing blanks are
    // padding.
    private static string ToName(ReadOnlySpan<byte> file) => Encoding.UTF8.GetString(file.TrimEnd((byte)' '));

    // The value of a specifier such as STATUS, which may be in either case
    // and followed by blanks.
    private static string Keyword(ReadOnlySpan<byte> value) => Encoding.ASCII.GetString(value.TrimEnd((byte)' ')).ToUpperInvariant();

    private static int ToStatus(Exception exception) => exception switch
    {
        FileNotFoundException or DirectoryNotFoundException => NoSuchFile,
        UnauthorizedAccessException => NotPermitted,
        IOException io when io.IsDiskFull() => NoSpace,
        _ => SystemFailure,
    };

    private Unit? Find(int unit) => (uint)unit < FastUnits ? _fast[unit] : _others.GetValueOrDefault(unit);

    // What a request's name stands for: to this context's own FortranIO
    // where one is set and takes the file, and to the shared one
    // otherwise. A context with none of its own asks the shared one and
    // nothing more, as it did before there were any.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryResolve(in FortranFileRequest request, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IFortranFileConnection? connection) =>
        (Local is { } local && local.TryResolve(in request, out connection)) || _io.TryResolve(in request, out connection);

    // The unit a file is connected to: a file is the same one where what
    // two names stand for is.
    private Unit? FindByConnection(IFortranFileConnection connection)
    {
        foreach (var unit in _fast)
        {
            if (unit is { IsScratch: false, Connection: { } has } && has.IsEquivalentTo(connection))
            {
                return unit;
            }
        }

        foreach (var unit in _others.Values)
        {
            if (unit is { IsScratch: false, Connection: { } has } && has.IsEquivalentTo(connection))
            {
                return unit;
            }
        }

        return null;
    }

    private void Connect(Unit unit)
    {
        if ((uint)unit.Number < FastUnits)
        {
            _fast[unit.Number] = unit;
        }
        else
        {
            _others[unit.Number] = unit;
        }
    }

    private void Disconnect(Unit unit, bool delete, FortranProgramUnit programUnit)
    {
        if ((uint)unit.Number < FastUnits)
        {
            _fast[unit.Number] = null;
        }
        else
        {
            _others.Remove(unit.Number);
        }

        if (!delete)
        {
            Settle(unit);
        }

        // A file whose handler throws is one unit fewer on it all the
        // same, and is not deleted.
        try
        {
            OnFileClosing(unit, programUnit, delete);
        }
        catch
        {
            End(unit);
            throw;
        }

        // A file is deleted by what opened it, whatever its name would
        // stand for by now: through its connection, which that ends.
        if (delete && !unit.IsScratch && unit.Connection is { } connection)
        {
            connection.Delete(programUnit);
        }
        else
        {
            End(unit);
        }
    }

    // Ends a unit's being the screen or keyboard: an OPEN or a CLOSE on it
    // does, for good.
    private void RemoveStandard(int unit)
    {
        if (_standard.Remove(unit))
        {
            ReleaseStandard(unit switch { 5 => 0, 6 => 1, _ => 2 });
        }
    }

    // Disposes what a unit was given for a screen or keyboard, which gives
    // back what a provider's file holds and leaves a host's writer or
    // reader as it is.
    private void ReleaseStandard(int index)
    {
        if (_standardUnits[index] is { } unit)
        {
            End(unit);
        }

        _standardUnits[index] = null;
        _standardSources[index] = null;
    }

    // Notes what a statement that names a unit or a file is, for whoever
    // it reaches. Three stores, which no read was measured to be slower by.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetCurrent(FortranProgramUnit programUnit, int unit, int record = 0)
    {
        CurrentProgramUnit = programUnit;
        CurrentUnit = unit;
        CurrentRecord = record;
    }

    private int Fail(int status, string message)
    {
        LastError = message;
        return status;
    }

    // One connection of a unit to a file.
    private sealed class Unit(int number, FortranFile file, IFortranFileConnection? connection, string name, bool isDirect, bool isFormatted, bool isScratch, int recordLength)
    {
        public int Number { get; } = number;

        public FortranFile File { get; } = file;

        // Whether the file can be read and written at any position. One
        // that cannot is text in the order it comes: a screen, a keyboard.
        public bool CanSeek { get; } = file.CanSeek;

        // Which of the units a program starts with this is, where no file
        // was opened on it.
        public FortranStandardUnit Standard { get; init; }

        // What the unit's file is to the FortranIO it was opened through,
        // which it is closed and deleted through whatever a name would
        // stand for by then; none for a screen or keyboard that is a
        // host's writer or reader, or nobody's.
        public IFortranFileConnection? Connection { get; } = connection;

        public string Name { get; } = name;

        public bool IsDirect { get; } = isDirect;

        public bool IsFormatted { get; } = isFormatted;

        public bool IsScratch { get; } = isScratch;

        // Whether a blank in a number read from the unit is a zero, as
        // OPEN said with BLANK, until a format says otherwise.
        public bool BlanksAreZeros { get; init; }

        // For direct access: the number after that of the last record
        // read or written, which INQUIRE answers with.
        public int NextRecord { get; set; } = 1;

        // Whether the file is of the other byte order than the machine,
        // so that every number of an unformatted transfer, and the counts
        // around a record in sequence, are turned round on the way.
        public bool Swaps { get; init; }

        // The bytes in a record, for direct access.
        public int RecordLength { get; } = recordLength;

        // Where the next record begins, for sequential access.
        public long Position { get; set; }

        // Whether the last statement on the unit wrote, which makes what
        // it wrote the end of the file.
        public bool HasWritten { get; set; }

        // Whether a read has found the end of the file.
        public bool IsAtEnd { get; set; }

        // The part of the file read ahead to find the ends of lines: the
        // bytes, where the first of them lies in the file, how many there
        // are, and whether the file ends with them.
        public byte[]? Buffer { get; set; }

        public long BufferStart { get; set; } = -1;

        public int BufferCount { get; set; }

        public bool BufferEndsFile { get; set; }

        // For a file that cannot seek: how many of the bytes read ahead
        // the lines already given took, and whether a line feed that comes
        // next belongs to the ending of the line before.
        public int BufferTaken { get; set; }

        public bool SkipsLineFeed { get; set; }
    }
}
