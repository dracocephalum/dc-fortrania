using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// A module of named constants, and units that use it: only some of its
/// names, under other names; every name; a module that uses another; the
/// language's own module of kinds; and the module standing after its
/// users among the files. The expected lines are what the reference
/// compiler's program wrote.
/// </summary>
public sealed class TranslatorModuleTests : IDisposable
{
    private const string Limits =
        """
        ! A module of constants: what a library says its numbers by.
        module limits
           use kinds_of, only: sp, dp      ! a module that uses another
           implicit none
           real(dp), parameter :: dzero = 0.0_dp, dhalf = 0.5_dp
           real(dp), parameter :: dsafmin = real ( radix ( 0._dp ), dp )**max ( &
              minexponent ( 0._dp ) - 1, 1 - maxexponent ( 0._dp ) )
           real(sp), parameter :: ssmall = epsilon ( 1._sp ) * 0.5_sp
           complex(dp), parameter :: zunit = ( 0.0_dp, 1.0_dp )
           integer, parameter :: most = 3 * 4, least = -most
           logical, parameter :: careful = .true.
           character*4, parameter :: prefix = 'D'
        end module limits
        """;

    private const string KindsOf =
        """
        module kinds_of
           integer, parameter :: sp = kind ( 1.e0 )
           integer, parameter :: dp = kind ( 1.d0 )
        end module kinds_of
        """;

    private const string Users =
        """
        ! Stands before the modules it uses among the files.
        subroutine users ( log )
           use limits, only: wp => dp, zero => dzero, half => dhalf, safmin => dsafmin, &
                             zunit, most, careful, prefix
           character*(*) log
           real(wp) :: x
           complex(wp) :: z
           integer :: p
           p = 22
           open ( p, file=log, status='new' )
           x = zero + half * 3
           z = zunit * zunit
           write ( p, '(a,f6.2,2f6.1,i4,l2)' ) 'only  ', x, z, most, careful
           write ( p, '(a,es24.16,1x,3a)' ) 'folded', safmin, '[', prefix, ']'
           call every ( p )
           call own ( p )
           close ( p )
        end subroutine users

        subroutine every ( p )
           use limits, tiny => ssmall
           integer p
           real(sp) :: s
           s = tiny
           write ( p, '(a,es16.8,2i4,f6.2)' ) 'every ', s, least, dp, dhalf
        end subroutine every

        subroutine own ( p )
           use, intrinsic :: iso_fortran_env, only: real64, int32
           integer(int32) p
           real(real64) :: d
           d = 0.1_real64
           write ( p, '(a,f20.17,2i3)' ) 'own   ', d, real64, int32
        end subroutine own
        """;

    private static readonly string[] Expected =
    [
        "only    1.50  -1.0   0.0  12 T",
        "folded  2.2250738585072014-308 [D   ]",
        "every   5.96046448E-08 -12   8  0.50",
        "own    0.10000000000000001  8  4",
    ];

    private readonly LoggedTranslation _translation = new();

    public void Dispose() => _translation.Dispose();

    [Fact]
    public void Run_WhenUnitsUseAModuleOfConstants_ShouldWriteWhatTheReferenceCompilersProgramWrites()
    {
        // Arrange: the users stand first among the files, and the module
        // that is used by the other after it.
        _translation.Add("a_users.f90", Users);
        _translation.Add("z_limits.f90", Limits);

        // Act
        var lines = _translation.Run("kinds_of.f90", KindsOf, "USERS");

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Run_WhenAModuleHasConstantsOfEveryType_ShouldWriteAClassOfThemThatAHostReadsWithNoContext()
    {
        // Arrange
        _translation.Add("z_limits.f90", Limits);
        _translation.Add("a_users.f90", Users);

        // Act
        _translation.Run("kinds_of.f90", KindsOf, "USERS");
        var module = File.ReadAllText(Path.Combine(_translation.Output, "Example.Toolkit", "Generated", "Core", "Modules.LIMITS.g.cs"));
        var users = File.ReadAllText(Path.Combine(_translation.Output, "Example.Toolkit", "Generated", "Core", "USERS.g.cs"));

        // Assert: a number and a logical are constants of the target
        // language, a complex number a field that is read, and text its
        // bytes with the blanks of its length. What the module brought in
        // from another it shows as its own.
        module.ShouldContain("public static partial class Modules");
        module.ShouldContain("public static class LIMITS");
        module.ShouldContain("public const int DP = 8;");
        module.ShouldContain("public const double DHALF = 0.5;");
        module.ShouldContain("public const double DSAFMIN = 2.2250738585072014E-308;");
        module.ShouldContain("public const int LEAST = -12;");
        module.ShouldContain("public const bool CAREFUL = true;");
        module.ShouldContain("public static readonly FortranDoubleComplex ZUNIT = new FortranDoubleComplex(0.0, 1.0);");
        module.ShouldContain("public static ReadOnlySpan<byte> PREFIX => \"D   \"u8;");

        // And a unit that uses it names the module's own, under the name
        // its USE gives.
        users.ShouldContain("const double half = Modules.LIMITS.DHALF;");
        users.ShouldContain("const double safmin = Modules.LIMITS.DSAFMIN;");
        users.ShouldContain("const int most = Modules.LIMITS.MOST;");
    }

    [Theory]
    [InlineData("subroutine try|use nowhere|end subroutine try", "The module NOWHERE is used, and no source of the translation has it.")]
    [InlineData("subroutine try|use, intrinsic :: iso_nothing|end subroutine try", "ISO_NOTHING is used as a module of the language's own, and none of that name is known here.")]
    [InlineData("subroutine try|use kinds_of, only: qp|end subroutine try", "QP is asked of the module KINDS_OF, which has no such constant and no such procedure.")]
    [InlineData("subroutine try|use kinds_of, sp|end subroutine try", "SP is given no other name; without ONLY, a USE lists only names that are given another.")]
    [InlineData("subroutine try|use, external :: kinds_of|end subroutine try", "Only INTRINSIC may stand between USE and the two colons")]
    [InlineData("module holds|integer :: count|end module holds", "COUNT of the module HOLDS is no named constant; a variable of a module is not handled yet.")]
    [InlineData("module kinds_of|integer, parameter :: sp = 4|end module kinds_of", "The module KINDS_OF is defined here and in")]
    [InlineData("module first|use second|end module first|module second|use first|end module second", "The module FIRST uses a module that uses it in turn, straight or through others.")]
    public void Run_WhenAModuleOrAUseIsNotAsItIsToBe_ShouldSayHow(string body, string expected)
    {
        // Arrange
        _translation.Add("kinds_of.f90", KindsOf);

        // Act
        var result = _translation.Translate("try.f90", body.Replace('|', '\n') + "\n");

        // Assert
        result.Messages.Where(message => message.IsError).ShouldContain(message => message.Text.Contains(expected, StringComparison.Ordinal));
    }
}
