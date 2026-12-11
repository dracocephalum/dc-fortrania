// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// Unformatted transfer, by record number or of the next record in
/// sequence. A <c>READ</c> or <c>WRITE</c> is three kinds of call: one that
/// names the unit, and the record where it goes by number, one for each
/// item of the list, and one that ends the statement and gives its status.
/// After the first failure the rest of the statement does nothing. Items
/// are copied as the bytes they are, in the machine's own order, and each
/// number is turned round on the way where the unit's file is of the other.
/// </content>
/// <remarks>
/// A record in sequence has its length before it and after it, each a
/// count of 4 bytes in the machine's order, which is how the reference
/// compiler and the compilers in use beside it lay such a file out. The
/// counts are put on and taken off here, so a file sees bytes at an offset
/// as it does for any other access.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
sealed unsafe partial class FortranIOContext
{
    // The reference compiler library's numbers for a file in sequence that
    // is not laid out as one: the count of a record cut short, and a
    // record shorter than its count.
    private const int BadRecordCount = 5009;
    private const int CorruptFile = 5017;

    // The bytes of the count before and after a record in sequence.
    private const int CountBytes = sizeof(int);

    // From this length on a record in sequence is set against the file's
    // length before a buffer is made for it, which is a call to the system
    // for a file on disk. A count read from a file that is no such file,
    // or is of the other byte order, is as often as not a huge one.
    private const int CheckedRecordLength = 1 << 20;

    // The statement in progress: its unit, where its record's items begin
    // in the file, how far into the record's buffer the items have come and
    // where in it they end, and what has gone wrong so far.
    private Unit? _current;
    private long _recordStart;
    private int _recordPosition;
    private int _recordLimit;
    private int _status;
    private bool _isLoaded;

    // Whether the unit's file is of the other byte order.
    private bool _swaps;

    // The record being read or put together, which grows to the longest
    // record met.
    private byte[] _record = [];

    /// <summary>Begins an unformatted <c>READ</c> of the record a statement names by <c>REC</c>, of a unit opened for direct access.</summary>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    /// <param name="record">The number of the record, counted from one.</param>
    public void ReadUnformatted(FortranProgramUnit programUnit, int unit, int record)
    {
        SetCurrent(programUnit, unit, record);
        Begin(unit, record);
        _isLoaded = false;
    }

    /// <summary>Begins an unformatted <c>READ</c> of the next record of a unit opened for sequential access.</summary>
    /// <remarks>
    /// The items take the record's bytes from its start, and what they
    /// leave is passed over, so a statement with no item skips a record. An
    /// item past the record's end fails the statement, and the unit is
    /// after the record all the same.
    /// </remarks>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    public void ReadUnformatted(FortranProgramUnit programUnit, int unit)
    {
        SetCurrent(programUnit, unit);
        BeginSequential(unit);
        _isLoaded = false;
        _recordLimit = 0;
        if (_status != 0)
        {
            return;
        }

        var connected = _current!;
        if (connected.IsAtEnd)
        {
            _status = Fail(PastEndOfFile, $"Unit {unit} was read again after its end was reached.");
            return;
        }

        try
        {
            // What was written last is the end of the file, whatever the
            // file still holds after it.
            Span<byte> count = stackalloc byte[CountBytes];
            var read = connected.HasWritten ? 0 : connected.File.Read(connected.Position, count);
            if (read == 0)
            {
                connected.IsAtEnd = true;
                _status = Fail(EndOfFile, $"Unit {unit} has no more records.");
                return;
            }

            var length = read == CountBytes ? MemoryMarshal.Read<int>(count) : 0;
            if (_swaps)
            {
                length = BinaryPrimitives.ReverseEndianness(length);
            }

            if (read < CountBytes)
            {
                _status = Fail(BadRecordCount, $"Unit {unit} ends inside the count of a record: the file is not one written unformatted in sequence.");
                return;
            }

            if (length < 0)
            {
                _status = Fail(BadRecordCount, $"Unit {unit} has a record with a negative count, which is a record of two gigabytes or more written in pieces, or no such file; neither can be read.");
                return;
            }

            // The unit is after the record from here on, whatever the
            // items take of it. The count after the record is passed over
            // unread, as the reference compiler passes it.
            _recordStart = connected.Position + CountBytes;
            _recordLimit = length;
            connected.Position = _recordStart + length + CountBytes;
        }
        catch (IOException exception)
        {
            _status = Fail(SystemFailure, $"Unit {unit} could not be read: {exception.Message}");
        }
    }

    /// <summary>Begins an unformatted <c>WRITE</c> of the record a statement names by <c>REC</c>, of a unit opened for direct access.</summary>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    /// <param name="record">The number of the record, counted from one.</param>
    public void WriteUnformatted(FortranProgramUnit programUnit, int unit, int record)
    {
        SetCurrent(programUnit, unit, record);
        Begin(unit, record);
        if (_status != 0)
        {
            return;
        }

        if (!_current!.File.CanWrite)
        {
            _status = Fail(NotPermitted, $"Unit {unit} is connected to a file that cannot be written.");
            return;
        }

        // What the items do not fill is written as zeros.
        Array.Clear(_record, 0, _current.RecordLength);
    }

    /// <summary>Begins an unformatted <c>WRITE</c> of the next record of a unit opened for sequential access.</summary>
    /// <remarks>
    /// The record is as long as its items together, and goes to the file
    /// by one call when the statement ends. It becomes the last of the
    /// file: what the file held after it is gone.
    /// </remarks>
    /// <param name="programUnit">The program unit the statement is in.</param>
    /// <param name="unit">The unit number.</param>
    public void WriteUnformatted(FortranProgramUnit programUnit, int unit)
    {
        SetCurrent(programUnit, unit);
        BeginSequential(unit);
        if (_status != 0)
        {
            return;
        }

        if (!_current!.File.CanWrite)
        {
            _status = Fail(NotPermitted, $"Unit {unit} is connected to a file that cannot be written.");
            return;
        }

        // The buffer holds the record as the file is to: the count, the
        // items, the count again. The items begin after the first count
        // and leave room for the second.
        _recordPosition = CountBytes;
        _recordLimit = _record.Length - CountBytes;
    }

    /// <summary>Reads the next item of the list.</summary>
    /// <param name="address">Where the item is: a variable, or the first element of an array.</param>
    /// <param name="bytes">The bytes it takes, all elements together.</param>
    /// <param name="swapSize">
    /// The bytes of each part of the item that a byte order turns round as
    /// one: 1 for text, which it leaves alone, and the size of an element
    /// for numbers. It is read where the unit's file is of the other byte
    /// order than the machine.
    /// </param>
    public void Get(void* address, int bytes, int swapSize)
    {
        if (_status != 0)
        {
            return;
        }

        var unit = _current!;
        if (bytes > _recordLimit - _recordPosition)
        {
            _status = Fail(ShortRecord, $"Unit {unit.Number} was read past the end of a record of {_recordLimit} bytes.");
            return;
        }

        var item = new Span<byte>(address, bytes);
        try
        {
            if (!_isLoaded)
            {
                // An item that is the whole record is read straight to
                // where it goes. Nothing has been taken yet, so the record
                // is as long as its limit.
                var length = _recordLimit;
                var whole = bytes == length;
                if (!whole && _record.Length < length)
                {
                    if (length >= CheckedRecordLength && _recordStart + length > unit.File.Length)
                    {
                        _status = Fail(CorruptFile, $"Unit {unit.Number} has a record of {length} bytes by its count, which is more than the file holds: the file is cut short, is of the other byte order, or is not one written unformatted in sequence.");
                        return;
                    }

                    _record = new byte[length];
                }

                var target = whole ? item : _record.AsSpan(0, length);
                var read = unit.File.Read(_recordStart, target);
                if (read < length)
                {
                    if (_transfer == Transfer.UnformattedSequential)
                    {
                        _status = Fail(CorruptFile, $"Unit {unit.Number} ends inside a record of {length} bytes: the file is cut short, or is not one written unformatted in sequence.");
                        return;
                    }

                    if (read == 0)
                    {
                        _status = Fail(BadOption, $"Unit {unit.Number} has no record at the number asked for.");
                        return;
                    }

                    // A last record of direct access that the file ends in
                    // the middle of counts as followed by zeros.
                    target[read..].Clear();
                }

                _isLoaded = true;
                if (whole)
                {
                    _recordPosition = bytes;
                    if (_swaps)
                    {
                        ReverseEach(item, swapSize);
                    }

                    return;
                }
            }

            _record.AsSpan(_recordPosition, bytes).CopyTo(item);
            _recordPosition += bytes;
            if (_swaps)
            {
                ReverseEach(item, swapSize);
            }
        }
        catch (IOException exception)
        {
            _status = Fail(SystemFailure, $"Unit {unit.Number} could not be read: {exception.Message}");
        }
    }

    /// <summary>Writes the next item of the list.</summary>
    /// <param name="address">Where the item is: a variable, or the first element of an array.</param>
    /// <param name="bytes">The bytes it takes, all elements together.</param>
    /// <param name="swapSize">
    /// The bytes of each part of the item that a byte order turns round as
    /// one: 1 for text, which it leaves alone, and the size of an element
    /// for numbers. It is read where the unit's file is of the other byte
    /// order than the machine.
    /// </param>
    public void Put(void* address, int bytes, int swapSize)
    {
        if (_status != 0)
        {
            return;
        }

        if (bytes > _recordLimit - _recordPosition && !TryExtendRecord(bytes))
        {
            return;
        }

        var target = _record.AsSpan(_recordPosition, bytes);
        new ReadOnlySpan<byte>(address, bytes).CopyTo(target);
        _recordPosition += bytes;
        if (_swaps)
        {
            ReverseEach(target, swapSize);
        }
    }

    /// <summary>Ends a <c>READ</c>.</summary>
    /// <returns>Zero, or what went wrong.</returns>
    public int EndRead()
    {
        if (_transfer is not (Transfer.UnformattedDirect or Transfer.UnformattedSequential))
        {
            return EndText();
        }

        _transfer = Transfer.None;
        _current = null;
        return _status;
    }

    /// <summary>Ends a <c>WRITE</c>, which is when the record goes to the file. Nothing is written when an item failed.</summary>
    /// <returns>Zero, or what went wrong.</returns>
    public int EndWrite()
    {
        var transfer = _transfer;
        if (transfer is not (Transfer.UnformattedDirect or Transfer.UnformattedSequential))
        {
            return EndText();
        }

        _transfer = Transfer.None;
        var unit = _current;
        _current = null;
        if (_status != 0)
        {
            return _status;
        }

        try
        {
            if (transfer == Transfer.UnformattedDirect)
            {
                unit!.File.Write(_recordStart, _record.AsSpan(0, unit.RecordLength));
            }
            else
            {
                // The count goes before the items and after them, and the
                // three to the file by one call.
                var length = _recordPosition - CountBytes;
                var whole = _recordPosition + CountBytes;
                var count = unit!.Swaps ? BinaryPrimitives.ReverseEndianness(length) : length;
                MemoryMarshal.Write(_record, in count);
                MemoryMarshal.Write(_record.AsSpan(_recordPosition), in count);
                unit.File.Write(unit.Position, _record.AsSpan(0, whole));
                unit.Position += whole;

                // What was written is the end of the file from here on.
                unit.HasWritten = true;
                unit.IsAtEnd = false;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _status = Fail(ToStatus(exception), $"Unit {unit!.Number} could not be written: {exception.Message}");
        }

        return _status;
    }

    // Makes the file of a unit the current one. A unit no OPEN connected
    // is connected as a statement that reads or writes in sequence would
    // connect it, where the context names such files, so that a statement
    // with a record number then fails for that number, as the reference
    // compiler's does. A failure to open the file is the statement's,
    // with the status the OPEN would have given; with no name for such
    // files the unit has none, and the status is the one for that. The
    // screen and the keyboard are connected from the start, and no file
    // is made for them.
    private void ConnectCurrent(int unit, bool isFormatted)
    {
        _current = Find(unit);
        if (_current is not null)
        {
            return;
        }

        int? failed = null;
        if (CurrentProgramUnit is { } programUnit)
        {
            if (_standard.Contains(unit))
            {
                _current = FindStandard(programUnit, unit);
                failed = _current is null ? null : 0;
            }
            else
            {
                failed = OpenImplicitly(programUnit, unit, isFormatted);
            }
        }

        if (failed == 0)
        {
            _current ??= Find(unit);
        }
        else
        {
            _status = failed ?? Fail(NotConnected, $"Unit {unit} is not connected to a file.");
        }
    }

    private void Begin(int unit, int record)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        _status = 0;
        _transfer = Transfer.UnformattedDirect;
        _recordPosition = 0;
        _recordLimit = 0;
        ConnectCurrent(unit, isFormatted: false);
        _swaps = _current is { Swaps: true };

        if (_current is null)
        {
            // The status is set: the unit has no file.
        }
        else if (!_current.IsDirect || _current.IsFormatted)
        {
            _status = Fail(OptionConflict, $"Unit {unit} is not opened for unformatted direct access.");
        }
        else if (record < 1)
        {
            _status = Fail(BadOption, $"Unit {unit} has no record {record}: records are counted from one.");
        }
        else
        {
            _recordStart = (long)(record - 1) * _current.RecordLength;
            _current.NextRecord = record + 1;
            _recordLimit = _current.RecordLength;
            if (_record.Length < _current.RecordLength)
            {
                _record = new byte[_current.RecordLength];
            }
        }
    }

    private void BeginSequential(int unit)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        _status = 0;
        _transfer = Transfer.UnformattedSequential;
        _recordPosition = 0;
        ConnectCurrent(unit, isFormatted: false);
        _swaps = _current is { Swaps: true };

        if (_current is null)
        {
            // The status is set: the unit has no file.
        }
        else if (_current.IsFormatted)
        {
            _status = Fail(OptionConflict, $"Unit {unit} is opened for formatted transfer, and the statement has no format.");
        }
        else if (_current.IsDirect)
        {
            _status = Fail(MissingOption, $"Unit {unit} is opened for direct access, and the statement names no record.");
        }
    }

    // Turns round each run of so many bytes, where it stands: a number of
    // a file of the other byte order, or an array of them. Text, of size
    // one, is left as it is. Kept out of Get and Put, which are called for
    // every item and mostly have nothing to turn.
    private static void ReverseEach(Span<byte> bytes, int size)
    {
        switch (size)
        {
            case <= 1:
                break;
            case 2:
                var shorts = MemoryMarshal.Cast<byte, short>(bytes);
                BinaryPrimitives.ReverseEndianness(shorts, shorts);
                break;
            case 4:
                var ints = MemoryMarshal.Cast<byte, int>(bytes);
                BinaryPrimitives.ReverseEndianness(ints, ints);
                break;
            case 8:
                var longs = MemoryMarshal.Cast<byte, long>(bytes);
                BinaryPrimitives.ReverseEndianness(longs, longs);
                break;
            default:
                for (var start = 0; start + size <= bytes.Length; start += size)
                {
                    bytes.Slice(start, size).Reverse();
                }

                break;
        }
    }

    // Called when an item does not fit what is left of the record being
    // written. A record of direct access has its length and the statement
    // fails; one in sequence is as long as its items, and its buffer is
    // made longer. Kept out of Put, which is called for every item.
    private bool TryExtendRecord(int bytes)
    {
        var unit = _current!;
        if (_transfer != Transfer.UnformattedSequential)
        {
            _status = Fail(RecordOverrun, $"Unit {unit.Number} was written past the end of a record of {unit.RecordLength} bytes.");
            return false;
        }

        // The count is a signed number of 4 bytes, and the buffer one
        // array.
        var needed = (long)_recordPosition + bytes + CountBytes;
        if (needed > Array.MaxLength)
        {
            _status = Fail(RecordOverrun, $"Unit {unit.Number} was written a record of two gigabytes or more, which is not written yet.");
            return false;
        }

        var length = (int)Math.Min(Array.MaxLength, Math.Max(needed, Math.Max(256, 2L * _record.Length)));
        Array.Resize(ref _record, length);
        _recordLimit = length - CountBytes;
        return true;
    }
}
