// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.Collections.Generic;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>One item of a format, with the numbers written around its letter.</summary>
internal sealed class FormatItem
{
    public FormatKind Kind { get; init; }

    // How often the item is used before the next one; for a slash, how
    // many records end.
    public int Repeat { get; init; } = 1;

    // The field's width, or the count of columns passed over; -1 where an
    // A has none and takes the item's own length.
    public int Width { get; init; } = -1;

    // The digits after the point; for an integer, the fewest digits.
    public int Digits { get; init; } = -1;

    // The digits of an exponent, where the format gives them.
    public int ExponentDigits { get; init; } = -1;

    // The letter an exponent is written with.
    public byte Letter { get; init; }

    // Whether it is ES of Fortran 90: one digit before the point, whatever
    // the scale factor.
    public bool IsScientific { get; init; }

    public int Scale { get; init; }

    // Whether it is EN of Fortran 90: an exponent that is a multiple of
    // three, whatever the scale factor.
    public bool IsEngineering { get; init; }

    // For SP: whether a number that is not negative is written with a plus
    // sign from here. S and SS say that it is not.
    public bool ShowsPlus { get; init; }

    // For BN and BZ: whether a blank in a number read is a zero from here.
    public bool BlanksAreZeros { get; init; }

    public byte[] Characters { get; init; } = [];

    public List<FormatItem> Items { get; init; } = [];
}
