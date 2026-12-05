using System.Globalization;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// Thrown when a program unit uses something the emitter cannot translate
/// yet. The unit is valid FORTRAN; the gap is the emitter's.
/// </summary>
internal sealed class FortranUnsupportedConstructException : FortranDiagnosticException
{
    /// <summary>Initializes a new instance of the <see cref="FortranUnsupportedConstructException"/> class.</summary>
    public FortranUnsupportedConstructException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranUnsupportedConstructException"/> class.</summary>
    /// <param name="message">The message.</param>
    public FortranUnsupportedConstructException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranUnsupportedConstructException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The exception that led to this one.</param>
    public FortranUnsupportedConstructException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranUnsupportedConstructException"/> class.</summary>
    /// <param name="line">The one-based number of the line the construct is met on.</param>
    /// <param name="construct">What is not translated yet, as a noun phrase: "CHARACTER variables".</param>
    public FortranUnsupportedConstructException(int line, string construct)
        : base(line, string.Create(CultureInfo.InvariantCulture, $"Line {line}: {construct} cannot be translated yet."))
    {
        Construct = construct;
    }

    /// <summary>Gets what is not translated yet, or <see langword="null"/> when the exception was not made with it.</summary>
    public string? Construct { get; }
}
