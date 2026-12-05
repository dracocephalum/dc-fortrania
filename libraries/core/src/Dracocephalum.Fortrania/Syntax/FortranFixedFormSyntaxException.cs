using System.Globalization;

namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Thrown when fixed-form source breaks a rule of the source form itself,
/// before any statement is parsed: a continuation line with nothing to
/// continue, or a label field that holds something other than digits.
/// </summary>
internal sealed class FortranFixedFormSyntaxException : FortranDiagnosticException
{
    /// <summary>Initializes a new instance of the <see cref="FortranFixedFormSyntaxException"/> class.</summary>
    public FortranFixedFormSyntaxException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranFixedFormSyntaxException"/> class.</summary>
    /// <param name="message">What is wrong with the source.</param>
    public FortranFixedFormSyntaxException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranFixedFormSyntaxException"/> class.</summary>
    /// <param name="message">What is wrong with the source.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public FortranFixedFormSyntaxException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranFixedFormSyntaxException"/> class.</summary>
    /// <param name="line">The one-based number of the offending physical line.</param>
    /// <param name="message">What is wrong with that line.</param>
    public FortranFixedFormSyntaxException(int line, string message)
        : base(line, string.Create(CultureInfo.InvariantCulture, $"Line {line}: {message}"))
    {
    }
}
