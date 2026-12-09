// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Runtime.CompilerServices;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>The functions of the language that take a complex value apart.</content>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
static unsafe partial class Fortran
{
    // Below this a sum of two squares may have lost bits of the smaller
    // square to the smallest numbers there are: two to the power -900.
    private const double SmallestPlainSum = 1.1830521861667747E-271;

    /// <summary>Gives the size of a complex value, as <c>ABS</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>
    /// The square root of the sum of the squares of the parts, each step
    /// worked out in double precision and the result rounded to single,
    /// which is what the reference compiler's program gives.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Abs(FortranComplex value) =>
        (float)Math.Sqrt(((double)value.Real * value.Real) + ((double)value.Imaginary * value.Imaginary));

    /// <summary>Gives the size of a complex value, as <c>ABS</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>
    /// The square root of the sum of the squares of the parts, which is
    /// what the reference compiler's program gives. Where a square would
    /// overflow, or be too small to keep its bits, the parts are first
    /// scaled by a power of two, which changes no bit of them.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Abs(FortranDoubleComplex value)
    {
        var sum = (value.Real * value.Real) + (value.Imaginary * value.Imaginary);
        return sum is >= SmallestPlainSum and <= double.MaxValue ? Math.Sqrt(sum) : AbsScaled(value);
    }

    /// <summary>Gives the imaginary part of a complex value, as <c>AIMAG</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its imaginary part.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Aimag(FortranComplex value) => value.Imaginary;

    /// <inheritdoc cref="Aimag(FortranComplex)"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Aimag(FortranDoubleComplex value) => value.Imaginary;

    /// <summary>Gives the conjugate of a complex value, as <c>CONJG</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The value with its imaginary part negated.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranComplex Conjg(FortranComplex value) => new(value.Real, -value.Imaginary);

    /// <inheritdoc cref="Conjg(FortranComplex)"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FortranDoubleComplex Conjg(FortranDoubleComplex value) => new(value.Real, -value.Imaginary);

    /// <summary>
    /// Raises a complex value to an integer power by repeated
    /// multiplication, in the order the reference compiler's library
    /// multiplies, so that the result agrees with it to the last bit.
    /// </summary>
    /// <param name="value">The base.</param>
    /// <param name="exponent">The exponent; for a negative one the reciprocal of the base is raised to its size.</param>
    /// <returns>The power; one for an exponent of zero.</returns>
    /// <remarks>
    /// A square is not written as the product of the base with itself: the
    /// library multiplies one by it first, which gives another sign to a
    /// part that is zero.
    /// </remarks>
    public static FortranComplex Pow(FortranComplex value, int exponent)
    {
        var power = new FortranComplex(1, 0);
        if (exponent == 0)
        {
            return power;
        }

        if (exponent < 0)
        {
            value = power / value;
        }

        var remaining = (uint)Math.Abs((long)exponent);
        while (true)
        {
            if ((remaining & 1) != 0)
            {
                power *= value;
            }

            remaining >>= 1;
            if (remaining == 0)
            {
                return power;
            }

            value *= value;
        }
    }

    /// <inheritdoc cref="Pow(FortranComplex, int)"/>
    public static FortranDoubleComplex Pow(FortranDoubleComplex value, int exponent)
    {
        var power = new FortranDoubleComplex(1, 0);
        if (exponent == 0)
        {
            return power;
        }

        if (exponent < 0)
        {
            value = power / value;
        }

        var remaining = (uint)Math.Abs((long)exponent);
        while (true)
        {
            if ((remaining & 1) != 0)
            {
                power *= value;
            }

            remaining >>= 1;
            if (remaining == 0)
            {
                return power;
            }

            value *= value;
        }
    }

    /// <summary>Gives the square root of a complex value, as <c>SQRT</c> does: the one whose real part is not negative.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The root, worked out as the reference compiler's library works it out on Windows.</returns>
    public static FortranComplex Sqrt(FortranComplex value)
    {
        var real = value.Real;
        var imaginary = value.Imaginary;

        // On an axis the root is that of a real number: a negative one's
        // lies on the imaginary axis, on the side the sign of the zero
        // says, and an imaginary one's has two equal parts.
        if (imaginary == 0)
        {
            return real < 0
                ? new(0, MathF.CopySign(MathF.Sqrt(-real), imaginary))
                : new(real == 0 ? 0 : MathF.Sqrt(real), imaginary);
        }

        if (float.IsInfinity(imaginary))
        {
            return new(float.PositiveInfinity, imaginary);
        }

        if (real == 0)
        {
            var both = MathF.Sqrt(0.5f * MathF.Abs(imaginary));
            return new(both, MathF.CopySign(both, imaginary));
        }

        // The larger part of the root is the root of half the size and
        // half the real part's size, each halved before they are added so
        // that the sum cannot overflow where the root does not, and the
        // other part is half the imaginary part over it.
        var size = Abs(value);
        if (real > 0)
        {
            var larger = MathF.Sqrt((0.5f * size) + (0.5f * real));
            return new(larger, MathF.CopySign(MathF.Abs((0.5f * imaginary) / larger), imaginary));
        }
        else
        {
            var larger = MathF.Sqrt((0.5f * size) - (0.5f * real));
            return new(MathF.Abs((0.5f * imaginary) / larger), MathF.CopySign(larger, imaginary));
        }
    }

    /// <summary>Gives e to the power of a complex value, as <c>EXP</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The power.</returns>
    public static FortranComplex Exp(FortranComplex value)
    {
        // An imaginary part that is no finite number has no sine. The C
        // library then gives zero for e to minus infinity and infinity
        // for e to infinity, which is how zero to a power comes out as
        // zero, or as infinity where the power's real part is negative.
        if (!float.IsFinite(value.Imaginary))
        {
            return value.Real switch
            {
                float.NegativeInfinity => new(0, -0.0f),
                float.PositiveInfinity => new(float.PositiveInfinity, float.NaN),
                _ => new(float.NaN, float.NaN),
            };
        }

        var size = MathF.Exp(value.Real);

        // A value on the real axis stays on it, on the side its zero is
        // on. Where e to the real part is too large for the type, the
        // reference compiler's library gives an infinite imaginary part
        // too, and so does this, though the axis would be the answer.
        if (value.Imaginary == 0)
        {
            return float.IsInfinity(size) && float.IsFinite(value.Real)
                ? new(size, MathF.CopySign(float.PositiveInfinity, value.Imaginary))
                : new(size, value.Imaginary);
        }

        return new(size * MathF.Cos(value.Imaginary), size * MathF.Sin(value.Imaginary));
    }

    /// <summary>Gives the natural logarithm of a complex value, as <c>LOG</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The logarithm, its imaginary part from minus pi to pi.</returns>
    public static FortranComplex Log(FortranComplex value) =>
        new(MathF.Log(Abs(value)), MathF.Atan2(value.Imaginary, value.Real));

    /// <summary>Gives the sine of a complex value, as <c>SIN</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The sine.</returns>
    public static FortranComplex Sin(FortranComplex value) => new(
        MathF.Sin(value.Real) * MathF.Cosh(value.Imaginary),
        MathF.Cos(value.Real) * MathF.Sinh(value.Imaginary));

    /// <summary>Gives the cosine of a complex value, as <c>COS</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The cosine.</returns>
    public static FortranComplex Cos(FortranComplex value) => new(
        MathF.Cos(value.Real) * MathF.Cosh(value.Imaginary),
        -(MathF.Sin(value.Real) * MathF.Sinh(value.Imaginary)));

    /// <summary>Raises a complex value to a complex power, as <c>**</c> does where the exponent is no integer.</summary>
    /// <param name="value">The base.</param>
    /// <param name="exponent">The exponent.</param>
    /// <returns>e to the power of the exponent times the logarithm of the base.</returns>
    public static FortranComplex Pow(FortranComplex value, FortranComplex exponent) => Exp(exponent * Log(value));

    /// <summary>Gives the square root of a complex value, as <c>SQRT</c> does: the one whose real part is not negative.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The root, worked out as the reference compiler's library works it out on Windows.</returns>
    public static FortranDoubleComplex Sqrt(FortranDoubleComplex value)
    {
        var real = value.Real;
        var imaginary = value.Imaginary;

        // On an axis the root is that of a real number: a negative one's
        // lies on the imaginary axis, on the side the sign of the zero
        // says, and an imaginary one's has two equal parts.
        if (imaginary == 0)
        {
            return real < 0
                ? new(0, Math.CopySign(Math.Sqrt(-real), imaginary))
                : new(real == 0 ? 0 : Math.Sqrt(real), imaginary);
        }

        if (double.IsInfinity(imaginary))
        {
            return new(double.PositiveInfinity, imaginary);
        }

        if (real == 0)
        {
            var both = Math.Sqrt(0.5 * Math.Abs(imaginary));
            return new(both, Math.CopySign(both, imaginary));
        }

        // The larger part of the root is the root of half the size and
        // half the real part's size, each halved before they are added so
        // that the sum cannot overflow where the root does not, and the
        // other part is half the imaginary part over it.
        var size = Abs(value);
        if (real > 0)
        {
            var larger = Math.Sqrt((0.5 * size) + (0.5 * real));
            return new(larger, Math.CopySign(Math.Abs((0.5 * imaginary) / larger), imaginary));
        }
        else
        {
            var larger = Math.Sqrt((0.5 * size) - (0.5 * real));
            return new(Math.Abs((0.5 * imaginary) / larger), Math.CopySign(larger, imaginary));
        }
    }

    /// <summary>Gives e to the power of a complex value, as <c>EXP</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The power.</returns>
    public static FortranDoubleComplex Exp(FortranDoubleComplex value)
    {
        // An imaginary part that is no finite number has no sine. The C
        // library then gives zero for e to minus infinity and infinity
        // for e to infinity, which is how zero to a power comes out as
        // zero, or as infinity where the power's real part is negative.
        if (!double.IsFinite(value.Imaginary))
        {
            return value.Real switch
            {
                double.NegativeInfinity => new(0, -0.0),
                double.PositiveInfinity => new(double.PositiveInfinity, double.NaN),
                _ => new(double.NaN, double.NaN),
            };
        }

        var size = Math.Exp(value.Real);

        // A value on the real axis stays on it, on the side its zero is
        // on. Where e to the real part is too large for the type, the
        // reference compiler's library gives an infinite imaginary part
        // too, and so does this, though the axis would be the answer.
        if (value.Imaginary == 0)
        {
            return double.IsInfinity(size) && double.IsFinite(value.Real)
                ? new(size, Math.CopySign(double.PositiveInfinity, value.Imaginary))
                : new(size, value.Imaginary);
        }

        return new(size * Math.Cos(value.Imaginary), size * Math.Sin(value.Imaginary));
    }

    /// <summary>Gives the natural logarithm of a complex value, as <c>LOG</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The logarithm, its imaginary part from minus pi to pi.</returns>
    public static FortranDoubleComplex Log(FortranDoubleComplex value) =>
        new(Math.Log(Abs(value)), Math.Atan2(value.Imaginary, value.Real));

    /// <summary>Gives the sine of a complex value, as <c>SIN</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The sine.</returns>
    public static FortranDoubleComplex Sin(FortranDoubleComplex value) => new(
        Math.Sin(value.Real) * Math.Cosh(value.Imaginary),
        Math.Cos(value.Real) * Math.Sinh(value.Imaginary));

    /// <summary>Gives the cosine of a complex value, as <c>COS</c> does.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The cosine.</returns>
    public static FortranDoubleComplex Cos(FortranDoubleComplex value) => new(
        Math.Cos(value.Real) * Math.Cosh(value.Imaginary),
        -(Math.Sin(value.Real) * Math.Sinh(value.Imaginary)));

    /// <summary>Raises a complex value to a complex power, as <c>**</c> does where the exponent is no integer.</summary>
    /// <param name="value">The base.</param>
    /// <param name="exponent">The exponent.</param>
    /// <returns>e to the power of the exponent times the logarithm of the base.</returns>
    public static FortranDoubleComplex Pow(FortranDoubleComplex value, FortranDoubleComplex exponent) => Exp(exponent * Log(value));

    // The size of a value whose squares cannot be summed as they are. An
    // infinite part gives infinity whatever the other is, as the C library
    // has it; a part that is no number otherwise gives no number.
    private static double AbsScaled(FortranDoubleComplex value)
    {
        var real = Math.Abs(value.Real);
        var imaginary = Math.Abs(value.Imaginary);
        if (double.IsInfinity(real) || double.IsInfinity(imaginary))
        {
            return double.PositiveInfinity;
        }

        var larger = Math.Max(real, imaginary);
        if (larger == 0.0 || double.IsNaN(larger))
        {
            return larger;
        }

        var exponent = Math.ILogB(larger);
        real = Math.ScaleB(real, -exponent);
        imaginary = Math.ScaleB(imaginary, -exponent);
        return Math.ScaleB(Math.Sqrt((real * real) + (imaginary * imaginary)), exponent);
    }
}
