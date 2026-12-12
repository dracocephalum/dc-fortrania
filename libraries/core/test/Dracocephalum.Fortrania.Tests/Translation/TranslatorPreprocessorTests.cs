using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// A file that holds several builds by the conditions of the C
/// preprocessor, translated with the names a translation's settings
/// define. The expected lines are what the reference compiler's program
/// wrote with the same names defined for its own preprocessor.
/// </summary>
public sealed class TranslatorPreprocessorTests : IDisposable
{
    private const string Source =
        """
        ! One file that holds several builds, by the conditions of the C preprocessor.
        subroutine conds ( log )
           character*(*) log
           integer :: p
           p = 22
           open ( p, file=log, status='new' )
        #if defined(FAST) && LEVEL >= 3
           write ( p, '(a)' ) 'fast and high'
        #elif defined ( FAST )
           write ( p, '(a)' ) 'fast'
        #elif LEVEL
           write ( p, '(a)' ) 'level only'
        #else
           write ( p, '(a)' ) 'plain'
        #endif
        #ifdef FAST
        #  if LEVEL == 2 || LEVEL > 4
           write ( p, '(a)' ) 'two or past four'
        #  else
           write ( p, '(a)' ) 'another level'
        #  endif
        #endif
        #ifndef SLOW
           write ( p, '(a)' ) 'not slow'
        #else
        #  error never read
        #endif
        #if !defined(FAST) && ( LEVEL != 0 || 1 < 0 )
           write ( p, '(a)' ) 'level without fast'
        #endif
           close ( p )
        end subroutine conds
        """;

    private readonly LoggedTranslation _translation = new();

    public void Dispose() => _translation.Dispose();

    [Theory]
    [InlineData("", "plain|not slow")]
    [InlineData("FAST=1", "fast|another level|not slow")]
    [InlineData("FAST=1;LEVEL=3", "fast and high|another level|not slow")]
    [InlineData("FAST=1;LEVEL=2", "fast|two or past four|not slow")]
    [InlineData("LEVEL=7", "level only|not slow|level without fast")]
    public void Run_WhenAFileHasConditionsOfThePreprocessor_ShouldKeepTheLinesTheReferenceCompilersPreprocessorKeeps(string defined, string expected)
    {
        // Arrange
        foreach (var definition in defined.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = definition.Split('=');
            _translation.Definitions[parts[0]] = long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        }

        // Act
        var lines = _translation.Run("conds.F90", Source, "CONDS");

        // Assert
        lines.ShouldBe(expected.Split('|'));
    }

    [Fact]
    public void Run_WhenAFileOfFixedFormHasConditions_ShouldKeepItsLinesByThemToo()
    {
        // Arrange
        const string Fixed =
            "      SUBROUTINE FIXC ( LOG )\n      CHARACTER*(*) LOG\n      OPEN ( 22, FILE=LOG, STATUS='NEW' )\n#if defined(_OPENMP)\n      use omp_lib\n"
            + "      WRITE ( 22, '(A)' ) 'threads'\n#else\n      WRITE ( 22, '(A)' ) 'one thread'\n#endif\n      CLOSE ( 22 )\n      END\n";

        // Act
        var lines = _translation.Run("fixc.F", Fixed, "FIXC");

        // Assert
        lines.ShouldBe(["one thread"]);
    }

    [Theory]
    [InlineData("#if 1|x = 1", "The #if on this line has no #endif.")]
    [InlineData("#endif", "#endif has no #if to belong to.")]
    [InlineData("#else", "#else has no #if to belong to.")]
    [InlineData("#if 1|#else|#else|#endif", "has #else twice.")]
    [InlineData("#if 1|#else|#elif 1|#endif", "#elif follows the #else of the #if on line 2.")]
    [InlineData("#define N 3", "The line asks the C preprocessor for '#define', which is not handled")]
    [InlineData("#include \"a.h\"", "The line asks the C preprocessor for '#include', which is not handled")]
    [InlineData("#if 1 +|#endif", "'+' is not expected in a condition.")]
    [InlineData("#if ( 1|#endif", "')' is expected in a condition.")]
    [InlineData("#if defined|#endif", "A name is expected after 'defined'.")]
    [InlineData("#ifdef 3|#endif", "A name is expected after #ifdef or #ifndef, and nothing else.")]
    public void Run_WhenALineOfThePreprocessorIsMalformedOrNotOfItsConditions_ShouldSayHow(string body, string expected)
    {
        // Arrange
        var source = "subroutine try\ninteger x\n".Replace("\n", "\n", StringComparison.Ordinal);
        source = "subroutine try\n" + body.Replace('|', '\n') + "\nend subroutine try\n";

        // Act
        var result = _translation.Translate("try.F90", source);

        // Assert
        result.Messages.Where(message => message.IsError).ShouldContain(message => message.Text.Contains(expected, StringComparison.Ordinal));
    }
}
