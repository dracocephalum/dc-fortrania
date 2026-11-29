namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The program unit the tests' statements say they are in, where a test is
/// not about which one it is.
/// </summary>
internal static class ProgramUnits
{
    public static readonly FortranProgramUnit Caller = new(typeof(ProgramUnits), nameof(Caller));
}
