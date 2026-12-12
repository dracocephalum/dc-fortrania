using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// One name for several procedures of a module: functions chosen by the
/// type of what is given and by whether it is an array, subroutines
/// chosen the same way, a reference among the arguments of another, the
/// name used within its own module, and a second module that passes the
/// names on, one under another name. The expected lines are what the
/// reference compiler's program wrote.
/// </summary>
public sealed class TranslatorGenericInterfaceTests : IDisposable
{
    private const string Sizes =
        """
        ! One name for several procedures, chosen by what is given.
        module sizes
           implicit none
           interface size_of
              module procedure size_r, size_d
              module procedure size_v
           end interface size_of

           interface put
              module procedure put_i
              module procedure put_l, put_t
           end interface
        contains
           real function size_r ( x )
              real x
              size_r = abs ( x )
           end function size_r

           double precision function size_d ( x )
              double precision x
              size_d = abs ( x ) * 2.0d0
           end function size_d

           double precision function size_v ( v, n )
              integer n, i
              double precision v ( n )
              size_v = 0.0d0
              do i = 1, n
                 size_v = size_v + size_of ( v ( i ) )        ! its own module's name
              end do
           end function size_v

           subroutine put_i ( p, k )
              integer p, k
              write ( p, '(a,i6)' ) 'integer ', k
           end subroutine put_i

           subroutine put_l ( p, f )
              integer p
              logical f
              write ( p, '(a,l2)' ) 'logical ', f
           end subroutine put_l

           subroutine put_t ( p, t )
              integer p
              character*(*) t
              write ( p, '(3a)' ) 'text    [', t, ']'
           end subroutine put_t
        end module sizes

        module passes
           use sizes, only: measure => size_of, put
        end module passes
        """;

    private const string Users =
        """
        subroutine gens ( log )
           use sizes
           character*(*) log
           integer p, k
           real r
           double precision d, v ( 4 )
           p = 24
           open ( p, file=log, status='new' )
           r = -1.5
           d = -2.5d0
           do k = 1, 4
              v ( k ) = -k
           end do
           write ( p, '(a,3f8.2)' ) 'sizes   ', size_of ( r ), size_of ( d ), size_of ( v, 4 )
           write ( p, '(a,2f8.2)' ) 'nested  ', size_of ( size_of ( d ) - 7.0d0 ), size_of ( real ( size_of ( v, 3 ) ) )
           call put ( p, 42 )
           call put ( p, r .lt. 0.0 )
           if ( size_of ( r ) .gt. 1.0 ) call put ( p, 'a text' )
           select case ( int ( size_of ( d ) ) )
           case ( 5 )
              call put ( p, 5 )
           case default
              call put ( p, .false. )
           end select
           call other ( p )
           close ( p )
        end subroutine gens

        subroutine other ( p )
           use passes
           integer p
           call put ( p, int ( measure ( -3.0d0 ) ) )
           call put ( p, measure ( 1.0 ) .eq. 1.0 )
        end subroutine other
        """;

    private const string Pair =
        "module pair|interface both|module procedure one, two|end interface|contains|"
        + "subroutine one ( k )|integer k|k = 1|end subroutine one|"
        + "subroutine two ( x )|real x|x = 2.0|end subroutine two|end module pair|";

    private static readonly string[] Expected =
    [
        "sizes       1.50    5.00   20.00",
        "nested      4.00   12.00",
        "integer     42",
        "logical  T",
        "text    [a text]",
        "integer      5",
        "integer      6",
        "logical  T",
    ];

    private readonly LoggedTranslation _translation = new();

    public void Dispose() => _translation.Dispose();

    [Fact]
    public void Run_WhenANameStandsForSeveralProcedures_ShouldCallTheOneTheArgumentsSuit()
    {
        // Arrange
        _translation.Add("a_gens.f90", Users);

        // Act
        var lines = _translation.Run("sizes.f90", Sizes, "GENS");
        var users = File.ReadAllText(Path.Combine(_translation.Output, "Example.Toolkit", "Generated", "Core", "GENS.g.cs"));

        // Assert
        lines.ShouldBe(Expected);

        // Each reference is written as a call of one procedure, with
        // nothing left to choose when the program runs.
        users.ShouldContain("_SIZES.SIZE_R(&r)");
        users.ShouldContain("_SIZES.SIZE_D(&d)");
        users.ShouldContain("_SIZES.SIZE_V(v, ");
        users.ShouldContain("_SIZES.PUT_T(&p, ");
    }

    [Fact]
    public void Run_WhenANameStandsForSeveralProcedures_ShouldWriteAMethodOfThatNameForEachThatCSharpCanTellApart()
    {
        // Arrange
        _translation.Add("a_gens.f90", Users);

        // Act
        _translation.Run("sizes.f90", Sizes, "GENS");
        var module = File.ReadAllText(Path.Combine(_translation.Output, "Example.Toolkit", "Generated", "Core", "Modules.SIZES.g.cs"));

        // Assert: a host that knows the name the module gives them all
        // finds it, for each procedure.
        module.ShouldContain("public float SIZE_OF(float* x) => SIZE_R(x);");
        module.ShouldContain("public double SIZE_OF(double* x) => SIZE_D(x);");
        module.ShouldContain("public double SIZE_OF(double* v, int* n) => SIZE_V(v, n);");
        module.ShouldContain("public void PUT(int* p, byte* t, int t_len) => PUT_T(p, t, t_len);");

        // An integer and a logical are both kept as an integer, so the
        // two procedures that differ by that alone cannot both have the
        // name, and neither is given it.
        module.ShouldNotContain("=> PUT_I(");
        module.ShouldNotContain("=> PUT_L(");
        module.ShouldContain("// PUT stands for PUT_I as well, which has no method of that name");
        module.ShouldContain("// PUT stands for PUT_L as well, which has no method of that name");
    }

    [Theory]
    [InlineData(
        "subroutine try|use pair|call both ( 1.0d0 )|end subroutine try",
        "None of the procedures BOTH stands for takes the arguments it is given here, by their number, types and dimensions.")]
    [InlineData(
        "subroutine try|use pair|integer k ( 3 )|call both ( k )|end subroutine try",
        "None of the procedures BOTH stands for takes the arguments it is given here")]
    [InlineData(
        "subroutine try|use pair|call both ( 1, 2 )|end subroutine try",
        "None of the procedures BOTH stands for takes the arguments it is given here")]
    [InlineData(
        "subroutine try|use pair|call other ( both )|end subroutine try",
        "BOTH stands for several procedures and is named without arguments, which is not handled yet.")]
    [InlineData(
        "subroutine try|use pair, only: neither|end subroutine try",
        "NEITHER is asked of the module PAIR, which has no such constant and no such procedure.")]
    public void Translate_WhenAReferenceToSuchANameIsNotAsItIsToBe_ShouldSayHow(string body, string expected)
    {
        // Act
        var result = _translation.Translate("try.f90", (Pair + body).Replace('|', '\n') + "\n");

        // Assert
        result.Messages.Where(message => message.IsError).ShouldContain(message => message.Text.Contains(expected, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(
        "module m|interface g|module procedure a, missing|end interface|contains|subroutine a|end subroutine a|end module m",
        "The INTERFACE G names MISSING, and the module M has no procedure of that name.")]
    [InlineData(
        "module m|interface g|module procedure a, f|end interface|contains|subroutine a|end subroutine a|integer function f ( k )|integer k|f = k|end function f|end module m",
        "The INTERFACE G names functions and subroutines; the procedures of one name are all of one kind.")]
    [InlineData(
        "module m|interface|subroutine a ( k )|integer k|end subroutine a|end interface|end module m",
        "An INTERFACE without a name, which describes procedures of other units, is not handled yet.")]
    [InlineData(
        "module m|interface g|module procedure a|end interface h|contains|subroutine a|end subroutine a|end module m",
        "END INTERFACE names H, and the block that is open is G.")]
    [InlineData(
        "module m|interface g|integer k|end interface|end module m",
        "Only MODULE PROCEDURE statements are handled in the INTERFACE G yet.")]
    [InlineData(
        "module m|interface g|module procedure a|end module m",
        "The program unit ends with the INTERFACE on line 2 still open.")]
    [InlineData(
        "subroutine try|interface g|module procedure a|end interface|end subroutine try",
        "An INTERFACE that gives procedures one name stands in a module; elsewhere it is not handled yet.")]
    [InlineData(
        "subroutine try|module procedure a|end subroutine try",
        "The statement belongs to an INTERFACE block, and none is open.")]
    public void Translate_WhenAnInterfaceIsNotAsItIsToBe_ShouldSayHow(string body, string expected)
    {
        // Act
        var result = _translation.Translate("try.f90", body.Replace('|', '\n') + "\n");

        // Assert
        result.Messages.Where(message => message.IsError).ShouldContain(message => message.Text.Contains(expected, StringComparison.Ordinal));
    }
}
