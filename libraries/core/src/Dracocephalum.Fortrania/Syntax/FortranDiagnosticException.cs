namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Thrown when the FORTRAN being translated cannot be translated as it
/// stands, by whichever stage finds it: the form of its lines, a
/// statement, what its statements mean together, or what the writers
/// cannot write yet. The translator catches it where a file or a program
/// unit is done with, and reports it as a message of the run, so it is
/// never seen outside. An exception that is none of these is a fault of the
/// translator's own, and is let through.
/// </summary>
internal abstract class FortranDiagnosticException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="FortranDiagnosticException"/> class.</summary>
    protected FortranDiagnosticException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranDiagnosticException"/> class.</summary>
    /// <param name="message">What is wrong with the source.</param>
    protected FortranDiagnosticException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranDiagnosticException"/> class.</summary>
    /// <param name="message">What is wrong with the source.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    protected FortranDiagnosticException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FortranDiagnosticException"/> class.</summary>
    /// <param name="line">The one-based number of the line it is found on.</param>
    /// <param name="message">What is wrong there, the line said in it.</param>
    protected FortranDiagnosticException(int line, string message)
        : base(message) => Line = line;

    /// <summary>Gets the one-based number of the line it is found on, or zero when it is not known.</summary>
    public int Line { get; }
}
