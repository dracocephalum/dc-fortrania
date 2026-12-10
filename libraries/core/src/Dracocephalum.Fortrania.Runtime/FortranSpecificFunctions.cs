// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The functions of the language that a program may pass as arguments,
/// each under its specific name, in the form a passed procedure has: a
/// static method that is given what the procedure belongs to, which
/// these do not look at, and then the address of each argument. Each
/// gives what the same function gives where a program refers to it.
/// </summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
static unsafe class FortranSpecificFunctions
{
    /// <summary><c>AINT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float AINT(object target, float* x) => MathF.Truncate(*x);

    /// <summary><c>DINT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DINT(object target, double* x) => Math.Truncate(*x);

    /// <summary><c>ANINT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float ANINT(object target, float* x) => MathF.Round(*x, MidpointRounding.AwayFromZero);

    /// <summary><c>DNINT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DNINT(object target, double* x) => Math.Round(*x, MidpointRounding.AwayFromZero);

    /// <summary><c>NINT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static int NINT(object target, float* x) => Fortran.Nint(*x);

    /// <summary><c>IDNINT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static int IDNINT(object target, double* x) => Fortran.Nint(*x);

    /// <summary><c>IABS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static int IABS(object target, int* x) => Math.Abs(*x);

    /// <summary><c>ABS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float ABS(object target, float* x) => MathF.Abs(*x);

    /// <summary><c>DABS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DABS(object target, double* x) => Math.Abs(*x);

    /// <summary><c>CABS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float CABS(object target, FortranComplex* x) => Fortran.Abs(*x);

    /// <summary><c>MOD</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static int MOD(object target, int* x, int* y) => *x % *y;

    /// <summary><c>AMOD</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static float AMOD(object target, float* x, float* y) => *x % *y;

    /// <summary><c>DMOD</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static double DMOD(object target, double* x, double* y) => *x % *y;

    /// <summary><c>ISIGN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static int ISIGN(object target, int* x, int* y) => Fortran.Sign(*x, *y);

    /// <summary><c>SIGN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static float SIGN(object target, float* x, float* y) => MathF.CopySign(*x, *y);

    /// <summary><c>DSIGN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static double DSIGN(object target, double* x, double* y) => Math.CopySign(*x, *y);

    /// <summary><c>IDIM</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static int IDIM(object target, int* x, int* y) => Fortran.Dim(*x, *y);

    /// <summary><c>DIM</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static float DIM(object target, float* x, float* y) => Fortran.Dim(*x, *y);

    /// <summary><c>DDIM</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static double DDIM(object target, double* x, double* y) => Fortran.Dim(*x, *y);

    /// <summary><c>DPROD</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static double DPROD(object target, float* x, float* y) => (double)*x * *y;

    /// <summary><c>AIMAG</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float AIMAG(object target, FortranComplex* x) => Fortran.Aimag(*x);

    /// <summary><c>CONJG</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static FortranComplex CONJG(object target, FortranComplex* x) => Fortran.Conjg(*x);

    /// <summary><c>SQRT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float SQRT(object target, float* x) => MathF.Sqrt(*x);

    /// <summary><c>DSQRT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DSQRT(object target, double* x) => Math.Sqrt(*x);

    /// <summary><c>CSQRT</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static FortranComplex CSQRT(object target, FortranComplex* x) => Fortran.Sqrt(*x);

    /// <summary><c>EXP</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float EXP(object target, float* x) => MathF.Exp(*x);

    /// <summary><c>DEXP</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DEXP(object target, double* x) => Math.Exp(*x);

    /// <summary><c>CEXP</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static FortranComplex CEXP(object target, FortranComplex* x) => Fortran.Exp(*x);

    /// <summary><c>ALOG</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float ALOG(object target, float* x) => MathF.Log(*x);

    /// <summary><c>DLOG</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DLOG(object target, double* x) => Math.Log(*x);

    /// <summary><c>CLOG</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static FortranComplex CLOG(object target, FortranComplex* x) => Fortran.Log(*x);

    /// <summary><c>ALOG10</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float ALOG10(object target, float* x) => MathF.Log10(*x);

    /// <summary><c>DLOG10</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DLOG10(object target, double* x) => Math.Log10(*x);

    /// <summary><c>SIN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float SIN(object target, float* x) => MathF.Sin(*x);

    /// <summary><c>DSIN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DSIN(object target, double* x) => Math.Sin(*x);

    /// <summary><c>CSIN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static FortranComplex CSIN(object target, FortranComplex* x) => Fortran.Sin(*x);

    /// <summary><c>COS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float COS(object target, float* x) => MathF.Cos(*x);

    /// <summary><c>DCOS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DCOS(object target, double* x) => Math.Cos(*x);

    /// <summary><c>CCOS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static FortranComplex CCOS(object target, FortranComplex* x) => Fortran.Cos(*x);

    /// <summary><c>TAN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float TAN(object target, float* x) => MathF.Tan(*x);

    /// <summary><c>DTAN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DTAN(object target, double* x) => Math.Tan(*x);

    /// <summary><c>ASIN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float ASIN(object target, float* x) => MathF.Asin(*x);

    /// <summary><c>DASIN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DASIN(object target, double* x) => Math.Asin(*x);

    /// <summary><c>ACOS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float ACOS(object target, float* x) => MathF.Acos(*x);

    /// <summary><c>DACOS</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DACOS(object target, double* x) => Math.Acos(*x);

    /// <summary><c>ATAN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float ATAN(object target, float* x) => MathF.Atan(*x);

    /// <summary><c>DATAN</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DATAN(object target, double* x) => Math.Atan(*x);

    /// <summary><c>ATAN2</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static float ATAN2(object target, float* x, float* y) => MathF.Atan2(*x, *y);

    /// <summary><c>DATAN2</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The first argument.</param>
    /// <param name="y">The second argument.</param>
    /// <returns>The function's value.</returns>
    public static double DATAN2(object target, double* x, double* y) => Math.Atan2(*x, *y);

    /// <summary><c>SINH</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float SINH(object target, float* x) => MathF.Sinh(*x);

    /// <summary><c>DSINH</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DSINH(object target, double* x) => Math.Sinh(*x);

    /// <summary><c>COSH</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float COSH(object target, float* x) => MathF.Cosh(*x);

    /// <summary><c>DCOSH</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DCOSH(object target, double* x) => Math.Cosh(*x);

    /// <summary><c>TANH</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static float TANH(object target, float* x) => MathF.Tanh(*x);

    /// <summary><c>DTANH</c>.</summary>
    /// <param name="target">What a passed procedure belongs to; not looked at.</param>
    /// <param name="x">The argument.</param>
    /// <returns>The function's value.</returns>
    public static double DTANH(object target, double* x) => Math.Tanh(*x);
}
