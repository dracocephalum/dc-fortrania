// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A FORTRAN <c>COMPLEX*16</c> value: two <see langword="double"/> values, the
/// real part and then the imaginary one, and nothing else. The language has
/// a complex value take the storage of two reals in that order (ANSI
/// X3.9-1978, 17.1.1), and programs lean on it, so an array of these may be
/// read as an array of twice as many <see langword="double"/> values.
/// </summary>
/// <remarks>
/// <para>
/// The arithmetic is worked out as the reference compiler works it out, so
/// that a translated program gives its digits: a product as the four
/// products of the parts and two sums, and a quotient by scaling with the
/// larger part of the divisor first, which keeps a square of the divisor's
/// parts from overflowing. Each step is rounded to double precision.
/// </para>
/// <para>
/// <c>==</c> compares the parts as numbers are compared, so a value that
/// holds a part that is no number is equal to nothing, itself included;
/// <see cref="Equals(FortranDoubleComplex)"/> has such a value equal to itself, as the
/// platform's own numbers do, so that it can be a key.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
readonly struct FortranDoubleComplex : IEquatable<FortranDoubleComplex>
{
    /// <summary>Initializes a new instance of the <see cref="FortranDoubleComplex"/> struct.</summary>
    /// <param name="real">The real part.</param>
    /// <param name="imaginary">The imaginary part.</param>
    public FortranDoubleComplex(double real, double imaginary)
    {
        Real = real;
        Imaginary = imaginary;
    }

    /// <summary>Gets the real part.</summary>
    public double Real { get; }

    /// <summary>Gets the imaginary part.</summary>
    public double Imaginary { get; }

    /// <summary>Gives the value as it is.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The same value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranDoubleComplex operator +(FortranDoubleComplex value) => value;

    /// <summary>Gives the value with both its parts negated.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its negative.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranDoubleComplex operator -(FortranDoubleComplex value) => new(-value.Real, -value.Imaginary);

    /// <summary>Adds two values, part by part.</summary>
    /// <param name="left">The first.</param>
    /// <param name="right">The second.</param>
    /// <returns>Their sum.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranDoubleComplex operator +(FortranDoubleComplex left, FortranDoubleComplex right) =>
        new(left.Real + right.Real, left.Imaginary + right.Imaginary);

    /// <summary>Subtracts one value from another, part by part.</summary>
    /// <param name="left">What is subtracted from.</param>
    /// <param name="right">What is subtracted.</param>
    /// <returns>Their difference.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranDoubleComplex operator -(FortranDoubleComplex left, FortranDoubleComplex right) =>
        new(left.Real - right.Real, left.Imaginary - right.Imaginary);

    /// <summary>Multiplies two values.</summary>
    /// <param name="left">The first.</param>
    /// <param name="right">The second.</param>
    /// <returns>Their product.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranDoubleComplex operator *(FortranDoubleComplex left, FortranDoubleComplex right) => new(
        (left.Real * right.Real) - (left.Imaginary * right.Imaginary),
        (left.Real * right.Imaginary) + (left.Imaginary * right.Real));

    /// <summary>Divides one value by another.</summary>
    /// <param name="left">The dividend.</param>
    /// <param name="right">The divisor.</param>
    /// <returns>Their quotient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranDoubleComplex operator /(FortranDoubleComplex left, FortranDoubleComplex right)
    {
        // The divisor's smaller part over its larger one is at most one in
        // size, and the rest is worked out with that.
        if (Math.Abs(right.Real) < Math.Abs(right.Imaginary))
        {
            var ratio = right.Real / right.Imaginary;
            var scale = (right.Real * ratio) + right.Imaginary;
            return new(
                ((left.Real * ratio) + left.Imaginary) / scale,
                ((left.Imaginary * ratio) - left.Real) / scale);
        }
        else
        {
            var ratio = right.Imaginary / right.Real;
            var scale = (right.Imaginary * ratio) + right.Real;
            return new(
                ((left.Imaginary * ratio) + left.Real) / scale,
                (left.Imaginary - (left.Real * ratio)) / scale);
        }
    }

    /// <summary>Makes a complex value of a real one: the value as the real part, and an imaginary part of zero.</summary>
    /// <param name="value">The real value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator FortranDoubleComplex(double value) => new(value, 0);

    /// <summary>Makes a complex value of a real one of the other precision, converted to this type's.</summary>
    /// <param name="value">The real value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator FortranDoubleComplex(float value) => new(value, 0);

    /// <summary>Makes a complex value of an integer.</summary>
    /// <param name="value">The integer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator FortranDoubleComplex(int value) => new(value, 0);

    /// <summary>Makes a value of the complex type of the other precision, each part converted.</summary>
    /// <param name="value">The value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator FortranDoubleComplex(FortranComplex value) => new(value.Real, value.Imaginary);

    /// <summary>Gives the real part, which is what a complex value is as a real one.</summary>
    /// <param name="value">The value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator double(FortranDoubleComplex value) => value.Real;

    /// <summary>Gives the real part, converted to the other precision.</summary>
    /// <param name="value">The value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator float(FortranDoubleComplex value) => (float)value.Real;

    /// <summary>Gives the real part as an integer, what is after its point cut off.</summary>
    /// <param name="value">The value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator int(FortranDoubleComplex value) => (int)value.Real;

    /// <summary>Says whether two values are equal as numbers: both parts equal.</summary>
    /// <param name="left">The first.</param>
    /// <param name="right">The second.</param>
    /// <returns><see langword="true"/> where the real parts are equal and the imaginary parts are.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(FortranDoubleComplex left, FortranDoubleComplex right) =>
        left.Real == right.Real && left.Imaginary == right.Imaginary;

    /// <summary>Says whether two values differ as numbers: in either part.</summary>
    /// <param name="left">The first.</param>
    /// <param name="right">The second.</param>
    /// <returns><see langword="true"/> where the real parts differ or the imaginary parts do.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(FortranDoubleComplex left, FortranDoubleComplex right) => !(left == right);

    /// <inheritdoc/>
    public bool Equals(FortranDoubleComplex other) => Real.Equals(other.Real) && Imaginary.Equals(other.Imaginary);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FortranDoubleComplex other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Real, Imaginary);

    /// <summary>Gives the value as list-directed output writes it: the two parts in parentheses.</summary>
    /// <returns>The text.</returns>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"({Real:R},{Imaginary:R})");
}
