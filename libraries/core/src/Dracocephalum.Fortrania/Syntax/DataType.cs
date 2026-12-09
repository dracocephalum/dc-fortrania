using System.Diagnostics.CodeAnalysis;

namespace Dracocephalum.Fortrania.Syntax;

/// <summary>A FORTRAN 77 data type, as a constant has one and a type statement names one.</summary>
[SuppressMessage(
    "Naming",
    "CA1720:Identifier contains type name",
    Justification = "The members are named for the FORTRAN types they stand for, and INTEGER is one of them.")]
internal enum DataType
{
    /// <summary><c>INTEGER</c>.</summary>
    Integer,

    /// <summary><c>REAL</c>.</summary>
    Real,

    /// <summary><c>DOUBLE PRECISION</c>.</summary>
    DoublePrecision,

    /// <summary><c>COMPLEX</c>.</summary>
    Complex,

    /// <summary>
    /// <c>COMPLEX*16</c> or <c>DOUBLE COMPLEX</c>: a complex value whose
    /// parts are of double precision. FORTRAN 77 has no such type, and the
    /// libraries of its time are full of it. It stands after
    /// <see cref="Complex"/>, so that of two numeric types the later is
    /// still the one the other is brought to.
    /// </summary>
    DoubleComplex,

    /// <summary><c>LOGICAL</c>.</summary>
    Logical,

    /// <summary><c>CHARACTER</c>.</summary>
    Character,
}
