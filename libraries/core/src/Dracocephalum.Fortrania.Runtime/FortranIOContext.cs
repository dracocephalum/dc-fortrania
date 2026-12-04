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

    // What a file name stands for where the host registered nothing under
    // it here, which other contexts may share.
    private readonly FortranIO _io;

    // The units a program is most likely to use are found without a
    // dictionary; any other number is as good a unit, and only slower.
    private readonly Unit?[] _fast = new Unit?[FastUnits];
    private readonly Dictionary<int, Unit> _others = new();

    // Streams the host has given names. A name here is that stream, and
    // no provider is asked.
    private readonly Dictionary<string, Stream> _streams = new(StringComparer.Ordinal);

    // Bytes the host has given names, to be read and not written.
    private readonly Dictionary<string, ReadOnlyMemory<byte>> _images = new(StringComparer.Ordinal);

    // Which requests a registered name answers, where its host gave it a
    // condition; a name without one here answers all.
    private readonly Dictionary<string, FortranFileRequestPredicate> _conditions = new(StringComparer.Ordinal);

    // The units a program starts with: standard error, input and output.
    private readonly HashSet<int> _standard = new() { 0, 5, 6 };

    // What each of the three is while no file is opened on it, made when
    // the unit is first used, and what it was made from: the writer or
    // reader the host set here, or the providers. They lie in the order of
    // FortranStandardUnit, without its None.
    private readonly Unit?[] _standardUnits = new Unit?[3];
    private readonly object?[] _standardSources = new object?[3];

    // This context's units of files of the shared FortranIO, which it
    // lists to a host; made at the first OPEN, and forgotten when this is
    // disposed.
    private FortranIO.UnitList? _units;

    // The same of each FortranIO of the context's own it opened a file
    // through, Local: made at the first OPEN through each, and forgotten
    // when one more is made where no unit has a file of it any longer, or
    // when this is disposed. Setting Local touches none of them.
    private List<(FortranIO IO, FortranIO.UnitList Units)>? _localUnits;

    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="FortranIOContext"/> class.</summary>
    /// <param name="io">What decides what a file name stands for, which other contexts may have been given too; its maker's to dispose.</param>
    public FortranIOContext(FortranIO io)
    {
        ArgumentNullException.ThrowIfNull(io);
        _io = io;
    }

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
    /// <see cref="FortranIOOptions.DefaultProvider"/>. Bytes and streams
    /// registered here come before it, and the screen and the keyboard are
    /// the shared one's.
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
    public FortranIO? Local { get; set; }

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

    /// <summary>
    /// Gets the number of the record the statement being carried out names
    /// by <c>REC</c>, or the last one that was; zero for a statement that
    /// names none. Records are counted from one.
    /// </summary>
    public int CurrentRecord { get; private set; }

    /// <summary>
    /// Gives a stream a file name. From then on the name is that stream to
    /// every statement of this context: it exists, can be opened, and is
    /// read and written at any record, and no provider is asked about it.
    /// The stream is left open when its unit is closed.
    /// </summary>
    /// <param name="name">The name, as the program will give it; case and spelling count.</param>
    /// <param name="stream">A stream that can seek and be read. Nothing else may use it while it is registered.</param>
    /// <param name="condition">
    /// Which requests the name is that stream to, by the program unit that
    /// asks say; all of them when left <see langword="null"/>. A request
    /// it does not take goes to the providers as if nothing were
    /// registered.
    /// </param>
    public void Register(string name, Stream stream, FortranFileRequestPredicate? condition = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek || !stream.CanRead)
        {
            throw new ArgumentException("A stream taken for a file has to seek and be readable.", nameof(stream));
        }

        _images.Remove(name);
        _streams[name] = stream;
        SetCondition(name, condition);
    }

    /// <summary>
    /// Gives bytes held in memory a file name. From then on the name is, to
    /// this context, a file of those bytes that exists, can be opened and
    /// read at any record, and cannot be written, and no provider is asked
    /// about it. The bytes are not copied, and the
    /// same ones may be registered with any number of instances and read
    /// by all of them at once.
    /// </summary>
    /// <param name="name">The name, as the program will give it; case and spelling count.</param>
    /// <param name="bytes">The file's contents, which must not change while they are registered.</param>
    /// <param name="condition">
    /// Which requests the name is those bytes to, by the program unit that
    /// asks say; all of them when left <see langword="null"/>. A request
    /// it does not take goes to the providers as if nothing were
    /// registered.
    /// </param>
    public void Register(string name, ReadOnlyMemory<byte> bytes, FortranFileRequestPredicate? condition = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        _streams.Remove(name);
        _images[name] = bytes;
        SetCondition(name, condition);
    }

    /// <summary>Takes a name back from a stream or from bytes. A unit connected to them stays connected.</summary>
    /// <param name="name">The name they were registered under.</param>
    /// <returns>Whether the name was registered.</returns>
    public bool Unregister(string name) => _conditions.Remove(name) | _streams.Remove(name) | _images.Remove(name);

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
    /// <returns>Zero, or what went wrong.</returns>
    public int Open(
        FortranProgramUnit programUnit,
        int unit,
        ReadOnlySpan<byte> file = default,
        ReadOnlySpan<byte> status = default,
        ReadOnlySpan<byte> access = default,
        ReadOnlySpan<byte> form = default,
        int? recl = null,
        ReadOnlySpan<byte> convert = default)
    {
        SetCurrent(programUnit, unit);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        if (unit < 0)
        {
            return Fail(BadOption, $"Unit {unit} cannot be opened: a unit number is not negative.");
        }

        var name = NameOf(file);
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

        if (isDirect is null || isFormatted is null || wanted is null)
        {
            return Fail(BadOption, $"Unit {unit} cannot be opened: STATUS, ACCESS or FORM has a value the language does not know.");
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
        };

        // What the host registered here under the name comes before any
        // provider. Otherwise the shared input and output says once which
        // provider gives the file and how it is treated, and that provider
        // answers everything about it.
        IFortranFileProvider? provider = null;
        FortranIO.Opening? opening = null;
        var io = _io;
        string identity;
        FortranFile opened;
        try
        {
            var isRegistered = !isScratch && IsRegistered(in request);
            if (!isRegistered)
            {
                io = Resolve(ref request, out provider);
            }

            identity = provider is null || isScratch ? name : provider.Identify(in request);

            if (connected is not null)
            {
                if (!connected.IsScratch && identity == connected.Identity && provider == connected.Provider)
                {
                    return changes ? Fail(BadOption, $"Unit {unit} is connected already, and what OPEN asks would change the connection.") : 0;
                }

                Disconnect(connected, delete: connected.IsScratch, programUnit);
            }

            RemoveStandard(unit);

            if (isRegistered && _images.TryGetValue(name, out var image))
            {
                if (wanted == FortranFileStatus.New)
                {
                    return Fail(FileExists, $"The file {name} exists, and was to be opened as new.");
                }

                if (wanted == FortranFileStatus.Replace)
                {
                    return Fail(NotPermitted, $"The file {name} is held in memory for reading and cannot be replaced.");
                }

                opened = new MemoryFile(image);
            }
            else if (isRegistered && _streams.TryGetValue(name, out var stream))
            {
                if (wanted == FortranFileStatus.New)
                {
                    return Fail(FileExists, $"The file {name} exists, and was to be opened as new.");
                }

                if (wanted == FortranFileStatus.Replace)
                {
                    stream.SetLength(0);
                }

                opened = new StreamFile(stream, leaveOpen: true);
            }
            else if (provider is null)
            {
                return Fail(NoSuchFile, isScratch ? "No provider gives a scratch file." : $"No provider takes the file {name}.");
            }
            else
            {
                if (wanted is FortranFileStatus.Old or FortranFileStatus.New)
                {
                    var exists = io.Exists(provider, in request);
                    if (wanted == FortranFileStatus.Old && !exists)
                    {
                        return Fail(NoSuchFile, $"The file {name} does not exist.");
                    }

                    if (wanted == FortranFileStatus.New && exists)
                    {
                        return Fail(FileExists, $"The file {name} exists, and was to be opened as new.");
                    }
                }

                opened = io.Open(provider, in request, identity, GetUnits(io), out opening);
                if (!opened.CanSeek && (isDirect.Value || !isFormatted.Value))
                {
                    opened.Dispose();
                    FortranIO.Close(opening);
                    return Fail(OptionConflict, $"The file {name} takes bytes only in the order they come, and cannot be opened for direct access or unformatted.");
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Fail(StatusOf(exception), $"The file {name} could not be opened: {exception.Message}");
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
            order = io.ByteOrder;
        }

        var swaps = !isFormatted.Value && order != FortranByteOrder.Default && order != MachineOrder;
        Connect(new Unit(unit, opened, io, provider, name, identity, isDirect.Value, isFormatted.Value, isScratch, length) { Swaps = swaps, Treatment = request.Treatment, Opening = opening });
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
            return Fail(StatusOf(exception), $"Unit {unit} could not be closed: {exception.Message}");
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
    /// <returns>Zero, or what went wrong.</returns>
    public int InquireFile(
        FortranProgramUnit programUnit,
        ReadOnlySpan<byte> file,
        int* exist = null,
        int* opened = null,
        int* number = null,
        byte* name = null,
        int nameLength = 0,
        int* named = null)
    {
        SetCurrent(programUnit, unit: -1);
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        var asked = NameOf(file);
        Unit? connected = null;
        var exists = false;

        try
        {
            if (asked.Length > 0)
            {
                var request = new FortranFileRequest { IO = this, ProgramUnit = programUnit, Name = asked };
                if (IsRegistered(in request))
                {
                    connected = FindByIdentity(asked, provider: null);
                    exists = true;
                }
                else if (Resolve(ref request, out var provider) is var io && provider is not null)
                {
                    // Asked of the file as the rule that takes it holds
                    // it, which may have one of its own a program made.
                    connected = FindByIdentity(provider.Identify(in request), provider);
                    exists = connected is not null || io.Exists(provider, in request);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Fail(StatusOf(exception), $"The file {asked} could not be inquired about: {exception.Message}");
        }

        Set(exist, exists);
        Set(opened, connected is not null);
        Set(number, connected?.Number ?? -1);
        Set(named, true);
        SetText(name, nameLength, asked);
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
    /// <returns>Zero, or what went wrong.</returns>
    public int InquireUnit(
        FortranProgramUnit programUnit,
        int unit,
        int* exist = null,
        int* opened = null,
        int* number = null,
        byte* name = null,
        int nameLength = 0,
        int* named = null)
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
            return Fail(StatusOf(exception), $"Unit {unit} could not be rewound: {exception.Message}");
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
            return Fail(StatusOf(exception), $"Unit {unit} could not be flushed: {exception.Message}");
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

    /// <summary>Closes every unit. Scratch files are deleted, and what was registered is left as it is.</summary>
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

        if (_units is { } units)
        {
            _io.Forget(units);
        }

        if (_localUnits is { } lists)
        {
            foreach (var (io, list) in lists)
            {
                io.Forget(list);
            }

            lists.Clear();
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
            unit.File.Dispose();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            thrown ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
        }

        if (unit.Opening is { } opening)
        {
            FortranIO.Close(opening);
        }

        return thrown;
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
    private static string NameOf(ReadOnlySpan<byte> file) => Encoding.UTF8.GetString(file.TrimEnd((byte)' '));

    // The value of a specifier such as STATUS, which may be in either case
    // and followed by blanks.
    private static string Keyword(ReadOnlySpan<byte> value) => Encoding.ASCII.GetString(value.TrimEnd((byte)' ')).ToUpperInvariant();

    private static int StatusOf(Exception exception) => exception switch
    {
        FileNotFoundException or DirectoryNotFoundException => NoSuchFile,
        UnauthorizedAccessException => NotPermitted,
        IOException io when io.IsDiskFull() => NoSpace,
        _ => SystemFailure,
    };

    // Whether the host registered a stream or bytes here under the name a
    // request has, for requests such as this one.
    private bool IsRegistered(in FortranFileRequest request) =>
        (_streams.ContainsKey(request.Name) || _images.ContainsKey(request.Name))
        && (!_conditions.TryGetValue(request.Name, out var condition) || condition(in request));

    private void SetCondition(string name, FortranFileRequestPredicate? condition)
    {
        if (condition is null)
        {
            _conditions.Remove(name);
        }
        else
        {
            _conditions[name] = condition;
        }
    }

    private Unit? Find(int unit) => (uint)unit < FastUnits ? _fast[unit] : _others.GetValueOrDefault(unit);

    // Which FortranIO takes a request, and through which provider and how:
    // this context's own where one is set and its rules give the file a
    // provider, and the shared one otherwise. The request is given the
    // treatment.
    // A context with none of its own asks the shared one and nothing
    // more, as it did before there were any.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private FortranIO Resolve(ref FortranFileRequest request, out IFortranFileProvider? provider)
    {
        FortranFileTreatment treatment;
        if (Local is { } local && local.Resolve(in request, out treatment) is { } own)
        {
            provider = own;
            request = request with { Treatment = treatment };
            return local;
        }

        provider = _io.Resolve(in request, out treatment);
        request = request with { Treatment = treatment };
        return _io;
    }

    // This context's units of files of a FortranIO: of the shared one in a
    // field of its own, so that a context with none of its own looks
    // nothing up, and of one of its own among the few it opened through.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private FortranIO.UnitList GetUnits(FortranIO io) =>
        io == _io && _units is { } units ? units : GetUnitsCore(io);

    private FortranIO.UnitList GetUnitsCore(FortranIO io)
    {
        if (io == _io)
        {
            return _units ??= _io.MakeUnitList();
        }

        var lists = _localUnits ??= [];
        foreach (var (known, units) in lists)
        {
            if (known == io)
            {
                return units;
            }
        }

        // One more: those of the ones before that no unit has a file of
        // any longer go, so that a host that gives each call into a
        // program a FortranIO of its own leaves none of them behind.
        for (var index = lists.Count - 1; index >= 0; index--)
        {
            if (lists[index].Units.IsEmpty)
            {
                lists[index].IO.Forget(lists[index].Units);
                lists.RemoveAt(index);
            }
        }

        var made = io.MakeUnitList();
        lists.Add((io, made));
        return made;
    }

    // The unit a file is connected to: a file is the same one where the
    // same provider, or what was registered here, calls it the same.
    private Unit? FindByIdentity(string identity, IFortranFileProvider? provider)
    {
        foreach (var unit in _fast)
        {
            if (unit is { IsScratch: false } && unit.Provider == provider && unit.Identity == identity)
            {
                return unit;
            }
        }

        foreach (var unit in _others.Values)
        {
            if (!unit.IsScratch && unit.Provider == provider && unit.Identity == identity)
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

        try
        {
            OnFileClosing(unit, programUnit, delete);
        }
        finally
        {
            // A file that throws as it is closed is one unit fewer on it
            // all the same.
            try
            {
                unit.File.Dispose();
            }
            finally
            {
                if (unit.Opening is { } opening)
                {
                    FortranIO.Close(opening);
                }
            }
        }

        if (!delete || unit.IsScratch)
        {
            return;
        }

        // A file is deleted by whoever opened it, whatever its name would
        // stand for by now.
        if (unit.Provider is null)
        {
            Unregister(unit.Name);
            return;
        }

        var request = new FortranFileRequest
        {
            IO = this,
            ProgramUnit = programUnit,
            Unit = unit.Number,
            Name = unit.Name,
            AccessMethod = unit.IsDirect ? FortranFileAccessMethod.Direct : FortranFileAccessMethod.Sequential,
            Form = unit.IsFormatted ? FortranFileForm.Formatted : FortranFileForm.Unformatted,
            RecordLength = unit.RecordLength,
            Treatment = unit.Treatment,
        };
        unit.IO.Delete(unit.Provider, in request);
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
        _standardUnits[index]?.File.Dispose();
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
    private sealed class Unit(int number, FortranFile file, FortranIO io, IFortranFileProvider? provider, string name, string identity, bool isDirect, bool isFormatted, bool isScratch, int recordLength)
    {
        public int Number { get; } = number;

        public FortranFile File { get; } = file;

        // Whether the file can be read and written at any position. One
        // that cannot is text in the order it comes: a screen, a keyboard.
        public bool CanSeek { get; } = file.CanSeek;

        // Which of the units a program starts with this is, where no file
        // was opened on it.
        public FortranStandardUnit Standard { get; init; }

        // Who opened the file; none where it is a stream or bytes the
        // host registered here.
        public IFortranFileProvider? Provider { get; } = provider;

        // How the file was treated when it was opened, which a CLOSE that
        // deletes it says again: the rules are not asked a second time.
        public FortranFileTreatment Treatment { get; init; }

        // Its place among the units that have the file, given up when it
        // lets go of the file; none for a file a host registered.
        public FortranIO.Opening? Opening { get; init; }

        // The FortranIO the file was opened through, which it is closed
        // and deleted through whatever Local says by then: the shared one
        // for a file a host registered here, and for the screen and the
        // keyboard, whose provider is its console's.
        public FortranIO IO { get; } = io;

        public string Name { get; } = name;

        public string Identity { get; } = identity;

        public bool IsDirect { get; } = isDirect;

        public bool IsFormatted { get; } = isFormatted;

        public bool IsScratch { get; } = isScratch;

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
