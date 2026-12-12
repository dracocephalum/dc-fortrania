using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// Kinds, as Fortran 90 has them, in every place one may stand: after a
/// type, by <c>KIND=</c> or without, after a number, as the last argument
/// of a conversion, and before <c>FUNCTION</c>; given by a number, by a
/// named constant, and by <c>KIND</c> and the functions that choose one.
/// The expected lines are what the reference compiler's program wrote.
/// </summary>
public sealed class TranslatorKindTests : IDisposable
{
    private const string Source =
        """
        ! Kinds, as Fortran 90 has them, in every place one may stand.
        subroutine kinds ( log )
           character*(*) log
           integer, parameter :: sp = kind ( 1.e0 ), dp = kind ( 1.d0 )
           integer, parameter :: wp = selected_real_kind ( 12 ), ip = selected_int_kind ( 6 )
           integer, parameter :: twice = 2 * sp
           real(wp), parameter :: tenth = 0.1_wp, big = huge ( 0.0_wp )
           real(sp), parameter :: small = epsilon ( 1._sp )
           real(wp), parameter :: tsml = real ( radix ( 0._wp ), wp )**ceiling ( &
              ( minexponent ( 0._wp ) - 1 ) * 0.5_wp )
           real(wp), parameter :: tbig = real ( radix ( 0._wp ), wp )**floor ( &
              ( maxexponent ( 0._wp ) - digits ( 0._wp ) + 1 ) * 0.5_wp )
           real(sp), parameter :: root = sqrt ( 2.0_sp ), top = max ( 1.5_sp, small, 0.25_sp )
           real(wp), parameter :: safmin = real ( radix ( 0._wp ), wp )**max ( &
              minexponent ( 0._wp ) - 1, 1 - maxexponent ( 0._wp ) )
           integer, parameter :: whole = int ( -2.75_wp ) + abs ( -3 )
           real(kind=sp) :: s
           real(wp) :: d, v ( 3 )
           REAL(KIND=twice), external :: half
           complex(wp) :: z
           complex(kind=4) :: c
           integer(ip) :: i, p
           logical(4) :: same

           p = 22
           open ( p, file=log, status='new' )
           write ( p, '(a,4i3)' ) 'kinds ', sp, dp, wp, kind ( tenth )
           s = 0.1_sp ; d = 0.1_wp
           write ( p, '(a,f20.17,f20.17)' ) 'tenth ', s, d
           d = 0.1 ; write ( p, '(a,f20.17)' ) 'plain ', d
           d = 1.5e2_dp + 2_ip + 0.25_8
           write ( p, '(a,f10.3)' ) 'sum   ', d
           i = 7
           d = real ( i, wp ) / 3 ; s = real ( i, sp ) / 3 ; v = real ( i ) / 3
           write ( p, '(a,3f20.16)' ) 'third ', d, s, v ( 2 )
           z = cmplx ( 0.1_wp, tenth, kind=wp ) ; c = cmplx ( 0.1_wp, tenth )
           write ( p, '(a,2f20.17)' ) 'z     ', z
           write ( p, '(a,2f20.17)' ) 'c     ', c
           same = int ( 2.9_wp, ip ) == 2
           write ( p, '(a,l2,es12.4,es12.4)' ) 'limits', same, big, small
           write ( p, '(a,f8.3)' ) 'half  ', half ( 5.0_wp )
           write ( p, '(a,3es24.16)' ) 'folded', tsml, tbig, safmin
           write ( p, '(a,2es16.8,i4)' ) 'single', root, top, whole
           close ( p )
        end subroutine kinds

        real(kind(1.d0)) function half ( x )
           integer, parameter :: wp = kind ( 1.d0 )
           real(wp) x
           half = x * 0.5_wp
        end function half
        """;

    private static readonly string[] Expected =
    [
        "kinds   4  8  8  8",
        "tenth  0.10000000149011612 0.10000000000000001",
        "plain  0.10000000149011612",
        "sum      152.250",
        "third   2.3333333333333335  2.3333332538604736  2.3333332538604736",
        "z      0.10000000000000001 0.10000000000000001",
        "c      0.10000000149011612 0.10000000149011612",
        "limits T  1.7977+308  1.1921E-07",
        "half     2.500",
        "folded  1.4916681462400413-154  1.9979190722022350+146  2.2250738585072014-308",
        "single  1.41421354E+00  1.50000000E+00   1",
    ];

    private readonly LoggedTranslation _translation = new();

    public void Dispose() => _translation.Dispose();

    [Fact]
    public void Run_WhenTypesNumbersAndConversionsHaveKinds_ShouldWriteWhatTheReferenceCompilersProgramWrites()
    {
        // Act
        var lines = _translation.Run("kinds.f90", Source, "KINDS");

        // Assert
        lines.ShouldBe(Expected);
    }

    [Theory]
    [InlineData("real(16) :: x", "REAL of kind 16 is not supported")]
    [InlineData("integer(8) :: n", "INTEGER of kind 8 is not supported")]
    [InlineData("integer, parameter :: qp = selected_real_kind ( 30 )", "SELECTED_REAL_KIND asks for 30 digits, and no type here has more than 15.")]
    [InlineData("integer :: n|real(n) :: x", "A kind is a whole number known when translating")]
    [InlineData("real :: x|x = 1.5_np", "NP is the kind of a number, and is not a named constant known here to be a whole number.")]
    [InlineData("real :: x|x = 1.5d0_8", "has an exponent of double precision and a kind as well")]
    [InlineData("double precision(8) :: x", "A kind is given to a type that has its size already.")]
    [InlineData("real :: x|integer :: n|n = kind ( x + 1 )", "KIND is taken of a number as it is written or of a name declared before")]
    [InlineData("real :: x|x = max ( 1.0, b=2.0 )", "An argument given by name, B=, is not handled yet")]
    public void Run_WhenAKindIsNotKnownOrHasNoTypeHere_ShouldSayWhich(string body, string expected)
    {
        // Arrange
        var source = "subroutine try\n" + body.Replace('|', '\n') + "\nend subroutine try\n";

        // Act
        var result = _translation.Translate("try.f90", source);

        // Assert
        result.Messages.Where(message => message.IsError).ShouldContain(message => message.Text.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Run_WhenAFileOfFixedFormHasKinds_ShouldTakeThemThereToo()
    {
        // Arrange: kinds are of the language and not of the form.
        const string Fixed =
            "      SUBROUTINE FIXK ( LOG )\n      CHARACTER*(*) LOG\n      INTEGER, PARAMETER :: WP = KIND ( 1.D0 )\n      REAL(WP) X\n"
            + "      X = 0.1_WP\n      OPEN ( 22, FILE=LOG, STATUS='NEW' )\n      WRITE ( 22, '(F20.17)' ) X\n      CLOSE ( 22 )\n      END\n";

        // Act
        var lines = _translation.Run("fixk.f", Fixed, "FIXK");

        // Assert
        lines.ShouldBe([" 0.10000000000000001"]);
    }
}
