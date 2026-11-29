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
        public sealed class WRITER : FortranProgramUnit
        {
            public static readonly WRITER Value = new();

            private WRITER()
            {
            }
        }

        public sealed class CALLER : FortranProgramUnit
        {
            public static readonly CALLER Value = new();

            private CALLER()
            {
            }
        }

        public sealed class OPENER : FortranProgramUnit
        {
            public static readonly OPENER Value = new();

            private OPENER()
            {
            }
        }

        // Nested with them and no program unit, which the library leaves out.
        public sealed class Other
        {
        }
    }

    // A class of a program unit's kind that is nested where none is.
    public sealed class Stray : FortranProgramUnit
    {
    }
}
