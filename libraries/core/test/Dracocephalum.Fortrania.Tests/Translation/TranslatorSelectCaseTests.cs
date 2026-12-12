using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// <c>SELECT CASE</c>, as Fortran 90 has it: by a whole number, by text
/// and by a logical; a case of one value, of several and of runs with an
/// end left out; <c>CASE DEFAULT</c> wherever it stands; one inside
/// another; and a value that a function gives, worked out once. The
/// expected lines are what the reference compiler's program wrote.
/// </summary>
public sealed class TranslatorSelectCaseTests : IDisposable
{
    private const string Source =
        """
        ! SELECT CASE, as Fortran 90 has it, in its forms.
        subroutine selects ( log )
           character*(*) log
           integer :: p, i, calls, bump
           integer, parameter :: low = 2
           character*3 word ( 4 )
           character*8 found
           logical flag
           external bump
           data word / 'abc', 'm  ', 'xyz', 'no ' /

           p = 22
           open ( p, file=log, status='new' )
           do i = -1, 9
              select case ( i )          ! one value, several, runs
              case ( 0 )
                 found = 'zero'
              case ( 1, low, 3 )
                 found = 'small'
              case default               ! wherever it stands
                 found = 'other'
              case ( 4:6 )
                 found = 'middle'
              case ( :-1 )
                 found = 'below'
              case ( 9: )
                 found = 'top'
              end select
              write ( p, '(i3,1x,a)' ) i, found
           end do
           calls = 0
           select case ( bump ( calls ) * 2 )
           case ( 1 )
              found = 'one'
           case ( 2 )
              found = 'two'
           case ( 3: )
              found = 'more'
           end select
           write ( p, '(a,1x,a,i3)' ) 'once', found, calls
           do i = 1, 4
              select case ( word ( i ) )
              case ( 'abc' )
                 found = 'first'
              case ( 'k':'n', 'no' )
                 select case ( i )
                 case ( 2 )
                    found = 'run'
                 case default
                    found = 'listed'
                 end select
              case default
                 found = 'none'
              end select
              write ( p, '(a,1x,a)' ) word ( i ), found
           end do
           flag = i > 4
           select case ( flag )
           case ( .true. )
              found = 'yes'
           case ( .false. )
              found = 'no'
           end select
           write ( p, '(a)' ) found
           select case ( i )
           case default
              write ( p, '(a)' ) 'default alone'
           end select
           select case ( i + 100 )
           case ( 1 )
              write ( p, '(a)' ) 'never'
           end select
           close ( p )
        end subroutine selects

        integer function bump ( n )
           integer n
           n = n + 1
           bump = n
        end function bump
        """;

    private static readonly string[] Expected =
    [
        " -1 below   ",
        "  0 zero    ",
        "  1 small   ",
        "  2 small   ",
        "  3 small   ",
        "  4 middle  ",
        "  5 middle  ",
        "  6 middle  ",
        "  7 other   ",
        "  8 other   ",
        "  9 top     ",
        "once two       1",
        "abc first   ",
        "m   run     ",
        "xyz none    ",
        "no  listed  ",
        "yes     ",
        "default alone",
    ];

    private readonly LoggedTranslation _translation = new();

    public void Dispose() => _translation.Dispose();

    [Fact]
    public void Run_WhenAValueChoosesAmongCases_ShouldWriteWhatTheReferenceCompilersProgramWrites()
    {
        // Act
        var lines = _translation.Run("selects.f90", Source, "SELECTS");

        // Assert
        lines.ShouldBe(Expected);
    }

    [Theory]
    [InlineData("real :: x|select case ( x )|case ( 1.0 )|end select", "The value of a SELECT CASE is a whole number, a logical or text.")]
    [InlineData("integer :: n|select case ( n )|case ( 'a' )|end select", "A value of a CASE is not of the type of the value its SELECT CASE chooses by.")]
    [InlineData("logical :: l|select case ( l )|case ( .false.: )|end select", "A run of values in a CASE is of whole numbers or of text, and not of logicals.")]
    [InlineData("integer :: n|select case ( n )|case default|case default|end select", "A SELECT CASE has CASE DEFAULT more than once.")]
    [InlineData("integer :: n|select case ( n )|case ( : )|end select", "A run of values in a CASE has a least or a greatest value.")]
    [InlineData("integer :: n|select case ( n )|n = 1|case ( 1 )|end select", "CASE follows statements that stand between SELECT CASE and its first CASE")]
    [InlineData("integer :: n|case ( 1 )", "CASE has no SELECT CASE to belong to")]
    [InlineData("integer :: n|if ( n == 1 ) then|end select", "END SELECT has no SELECT CASE to close; the innermost open block is the block IF on line 3")]
    [InlineData("integer :: n|select case ( n )|case ( 1 )|else|end select", "ELSE has no block IF to belong to; the innermost open block is the SELECT CASE on line 3")]
    [InlineData("character*4 :: f|external f|select case ( f ( 1 ) )|case ( 'a' )|end select", "The value of a SELECT CASE is text that a function gives, which is not handled yet")]
    public void Run_WhenASelectCaseIsMalformedOrOfAKindNotHandled_ShouldSayHow(string body, string expected)
    {
        // Arrange
        var source = "subroutine try\n" + body.Replace('|', '\n') + "\nend subroutine try\n";

        // Act
        var result = _translation.Translate("try.f90", source);

        // Assert
        result.Messages.Where(message => message.IsError).ShouldContain(message => message.Text.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Run_WhenAFileOfFixedFormHasASelectCase_ShouldTakeItThereToo()
    {
        // Arrange
        const string Fixed =
            "      SUBROUTINE FIXS ( LOG )\n      CHARACTER*(*) LOG\n      INTEGER K\n      K = 5\n      OPEN ( 22, FILE=LOG, STATUS='NEW' )\n"
            + "      SELECT CASE ( K )\n      CASE ( 1:3 )\n         WRITE ( 22, '(A)' ) 'low'\n      CASE DEFAULT\n         WRITE ( 22, '(A)' ) 'high'\n"
            + "      END SELECT\n      CLOSE ( 22 )\n      END\n";

        // Act
        var lines = _translation.Run("fixs.f", Fixed, "FIXS");

        // Assert
        lines.ShouldBe(["high"]);
    }
}
