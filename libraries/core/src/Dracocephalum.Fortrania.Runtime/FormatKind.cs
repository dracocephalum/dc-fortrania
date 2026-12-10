// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>What one item of a format does.</summary>
internal enum FormatKind
{
    /// <summary>A parenthesized list of items, which may be repeated.</summary>
    Group,

    /// <summary><c>A</c>: characters.</summary>
    Text,

    /// <summary><c>I</c>: an integer.</summary>
    Integer,

    /// <summary><c>F</c>: a number with a fixed count of decimals.</summary>
    Fixed,

    /// <summary><c>E</c> or <c>D</c>: a number with an exponent.</summary>
    Exponent,

    /// <summary>
    /// <c>G</c>: a number without an exponent where its size allows and
    /// with one otherwise, and a value of any other type as that type's
    /// own letter has it.
    /// </summary>
    General,

    /// <summary><c>L</c>: a logical value.</summary>
    Logical,

    /// <summary><c>X</c>: columns passed over.</summary>
    Skip,

    /// <summary><c>T</c>, <c>TL</c> or <c>TR</c>: the column the next item begins at, counted from the first or from where the record has come to.</summary>
    Tab,

    /// <summary><c>S</c>, <c>SP</c> or <c>SS</c>: whether a number that is not negative is written with a plus sign.</summary>
    Sign,

    /// <summary>A slash: the end of a record.</summary>
    Slash,

    /// <summary>A colon: where format control stops when the list is used up.</summary>
    Colon,

    /// <summary>A dollar sign: the record is left open at its end.</summary>
    Dollar,

    /// <summary><c>P</c>: the scale factor.</summary>
    Scale,

    /// <summary><c>BN</c> or <c>BZ</c>: whether a blank in a number read counts for nothing or for a zero.</summary>
    Blanks,

    /// <summary>Characters written as they stand.</summary>
    Literal,
}
