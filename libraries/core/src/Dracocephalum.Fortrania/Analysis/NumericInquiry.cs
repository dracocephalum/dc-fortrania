using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// The functions of Fortran 90 that ask about a numeric type and not about
/// a value: the largest and smallest numbers it holds and the shape of its
/// model. The argument only names the type, and is not evaluated, so the
/// answer is a constant: the constant evaluator gives it where a constant
/// expression asks, and the emitter writes it as a literal. The answers are
/// those of the types the translation stores each Fortran type in.
/// </summary>
internal static class NumericInquiry
{
    public static bool Contains(string name) =>
        name is "HUGE" or "TINY" or "EPSILON" or "RADIX" or "DIGITS" or "MINEXPONENT" or "MAXEXPONENT";

    /// <summary>Answers one of the functions for one type.</summary>
    /// <returns>The answer, or <see langword="null"/> when the function does not take the type.</returns>
    public static Constant? Evaluate(string name, DataType type) => (name, type) switch
    {
        ("HUGE", DataType.Integer) => new Constant.Integer(int.MaxValue),
        ("HUGE", DataType.Real) => new Constant.Real(float.MaxValue),
        ("HUGE", DataType.DoublePrecision) => new Constant.DoublePrecision(double.MaxValue),

        // The smallest normal number: the platform's own Epsilon is the
        // smallest denormal one, which is not what TINY asks for.
        ("TINY", DataType.Real) => new Constant.Real(MathF.ScaleB(1.0f, -126)),
        ("TINY", DataType.DoublePrecision) => new Constant.DoublePrecision(Math.ScaleB(1.0, -1022)),

        // The gap between one and the next number above it.
        ("EPSILON", DataType.Real) => new Constant.Real(MathF.ScaleB(1.0f, -23)),
        ("EPSILON", DataType.DoublePrecision) => new Constant.DoublePrecision(Math.ScaleB(1.0, -52)),

        ("RADIX", DataType.Integer or DataType.Real or DataType.DoublePrecision) => new Constant.Integer(2),

        // The sign of an integer is not one of its digits.
        ("DIGITS", DataType.Integer) => new Constant.Integer(31),
        ("DIGITS", DataType.Real) => new Constant.Integer(24),
        ("DIGITS", DataType.DoublePrecision) => new Constant.Integer(53),

        // The model's fraction lies below one, so its exponents are one
        // more than those of IEEE 754, whose fraction lies below two.
        ("MINEXPONENT", DataType.Real) => new Constant.Integer(-125),
        ("MINEXPONENT", DataType.DoublePrecision) => new Constant.Integer(-1021),
        ("MAXEXPONENT", DataType.Real) => new Constant.Integer(128),
        ("MAXEXPONENT", DataType.DoublePrecision) => new Constant.Integer(1024),

        _ => null,
    };
}
