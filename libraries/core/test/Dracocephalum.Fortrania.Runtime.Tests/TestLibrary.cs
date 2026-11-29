namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// Stands for a translated library in tests of what the runtime reads from
/// one: a class with the classes of its program units nested in it, as the
/// translator emits them.
/// </summary>
internal sealed class TestLibrary
{
    public static class ProgramUnits
    {
        public sealed class WRITER : IFortranProgramUnit
        {
            private WRITER()
            {
            }
        }

        public sealed class CALLER : IFortranProgramUnit
        {
            private CALLER()
            {
            }
        }

        public sealed class OPENER : IFortranProgramUnit
        {
            private OPENER()
            {
            }
        }

        // Nested with them and no program unit, which the library leaves out.
        public sealed class Other
        {
        }
    }
}
