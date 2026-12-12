using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// Procedures inside procedures, which use nothing of the one they stand
/// in: inside a procedure of a module and inside one of the library, a
/// function and a subroutine, one that calls the one beside it and names
/// a constant of the module, one of the name of a procedure of the
/// library, one with a buffer, and a function typed by the letters the
/// unit it stands in gives. The expected lines are what the reference
/// compiler's program wrote.
/// </summary>
public sealed class TranslatorInternalProcedureTests : IDisposable
{
    private const string Tools =
        """
        ! Procedures inside procedures, which use nothing of the one they are in.
        module tools
           implicit none
           integer, parameter :: wide = 3
        contains
           integer function tripled ( k )
              integer k
              tripled = once ( k ) + twice ( k )
           contains
              integer function once ( n )
                 integer n
                 once = n
              end function once

              integer function twice ( n )
                 integer n
                 twice = once ( n ) * ( wide - 1 )        ! beside it, and of the module
              end function twice
           end function tripled

           subroutine clamp ( x )
              double precision x
              call limit ( x, 10.0d0 )
           contains
              subroutine limit ( v, top )
                 double precision v, top
                 if ( v .gt. top ) v = top
              end subroutine limit
           end subroutine clamp
        end module tools
        """;

    private const string Users =
        """
        subroutine inner ( log )
           use tools
           implicit double precision ( d )
           character*(*) log
           integer p, once
           double precision x
           external once
           p = 25
           open ( p, file=log, status='new' )
           x = 12.5d0
           call clamp ( x )
           write ( p, '(a,i4,f8.2)' ) 'module  ', tripled ( 4 ), x
           ! once is the library's here; the one inside TRIPLED is not seen
           write ( p, '(a,2i4,f8.2)' ) 'library ', once ( 4 ), wide, dhalf ( 5.0d0 )
           call report ( p, 7 )
           close ( p )
        contains
           subroutine report ( unit, k )
              integer unit, k
              double precision buffer ( 200 )
              integer i
              do i = 1, 200
                 buffer ( i ) = dhalf ( dble ( i ) )
              end do
              write ( unit, '(a,i4,f8.2)' ) 'inside  ', tripled ( k ) + wide, buffer ( 200 )
           end subroutine report

           function dhalf ( d )
              dhalf = d / 2.0d0
           end function dhalf
        end subroutine inner

        integer function once ( n )
           integer n
           once = -n
        end function once
        """;

    private static readonly string[] Expected =
    [
        "module    12   10.00",
        "library   -4   3    2.50",
        "inside    24  100.00",
    ];

    private readonly LoggedTranslation _translation = new();

    public void Dispose() => _translation.Dispose();

    [Fact]
    public void Run_WhenProceduresStandInsideOthers_ShouldWriteWhatTheReferenceCompilersProgramWrites()
    {
        // Arrange
        _translation.Add("a_inner.f90", Users);

        // Act
        var lines = _translation.Run("tools.f90", Tools, "INNER");
        var folder = Path.Combine(_translation.Output, "Example.Toolkit", "Generated", "Core");

        // Assert
        lines.ShouldBe(Expected);

        // Each is a procedure beside the one it stood in, in the same
        // class, under a name no program can write; the library's ONCE
        // is another.
        File.Exists(Path.Combine(folder, "Modules.TOOLS.TRIPLED_inner_ONCE.g.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(folder, "INNER_inner_REPORT.g.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(folder, "ONCE.g.cs")).ShouldBeTrue();
        File.ReadAllText(Path.Combine(folder, "Modules.TOOLS.TRIPLED.g.cs")).ShouldContain("TRIPLED_inner_ONCE(k) + TRIPLED_inner_TWICE(k)");

        // A function given no type keeps the one the letters of the unit
        // it stood in give it, whatever letter its new name begins with.
        File.ReadAllText(Path.Combine(folder, "INNER_inner_DHALF.g.cs")).ShouldContain("public double INNER_inner_DHALF(double* d)");
    }

    [Theory]
    [InlineData(
        "subroutine h|integer k|k = 1|call t|contains|subroutine t|k = 2|end subroutine t|end subroutine h",
        "T, a procedure inside H, names K of H; a procedure inside another that uses what that one has is not handled yet.")]
    [InlineData(
        "subroutine h ( k )|integer k|call t|contains|subroutine t|print *, k|end subroutine t|end subroutine h",
        "T, a procedure inside H, names K of H")]
    [InlineData(
        "subroutine h|integer n|parameter ( n = 3 )|call t|contains|subroutine t|print *, n|end subroutine t|end subroutine h",
        "T, a procedure inside H, names N of H")]
    [InlineData(
        "subroutine h|character*4 c|c = f ( )|contains|character*4 function f ( )|f = 'abcd'|end function f|end subroutine h",
        "F, a function inside H, gives text, which is not handled yet for a function inside another unit.")]
    [InlineData(
        "subroutine h|call t|contains|subroutine t|end subroutine t|subroutine t|end subroutine t|end subroutine h",
        "H has two procedures of the name T inside it.")]
    [InlineData(
        "subroutine h|call t|contains|subroutine t|call u|contains|subroutine u|end subroutine u|end subroutine t|end subroutine h",
        "A procedure inside H has procedures of its own, which the language does not allow.")]
    [InlineData(
        "call t|contains|subroutine t|end subroutine t|end",
        "A program unit without a name has procedures of its own after CONTAINS, which is not handled yet.")]
    public void Translate_WhenAProcedureInsideAnotherIsNotHandled_ShouldSayWhy(string body, string expected)
    {
        // Act
        var result = _translation.Translate("try.f90", body.Replace('|', '\n') + "\n");

        // Assert
        result.Messages.Where(message => message.IsError).ShouldContain(message => message.Text.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Translate_WhenAUnitAndAProcedureInsideItUseTheSameModule_ShouldBringEachNameInOnce()
    {
        // Arrange
        _translation.Add("kinds.f90", "module kinds\n   integer, parameter :: wp = 8\nend module kinds\n");

        // Act
        var result = _translation.Translate(
            "try.f90",
            "subroutine h ( x )\n   use kinds\n   real(wp) x\n   x = t ( x )\ncontains\n   real(wp) function t ( y )\n      use kinds\n      use kinds, only: wp\n      real(wp) y\n      t = y\n   end function t\nend subroutine h\n");

        // Assert
        result.Messages.Where(message => message.IsError).ShouldBeEmpty();
    }
}
