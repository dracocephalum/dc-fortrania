using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// A module that has procedures of its own, and units that call them: a
/// procedure that calls one beside it, names a constant of its module and
/// calls a procedure of the library outside; a unit that brings one in
/// under another name while the library has a procedure of the same name;
/// a module that uses another and shows what it took; and the module
/// standing after its users among the files. The expected lines are what
/// the reference compiler's program wrote.
/// </summary>
public sealed class TranslatorModuleProcedureTests : IDisposable
{
    private const string Shapes =
        """
        ! A module with constants and procedures of its own.
        module shapes
           implicit none
           integer, parameter :: sides = 4
           double precision, parameter :: half = 0.5d0
        contains
           double precision function area ( w, h )
              double precision w, h
              area = w * h * scale ( 2.0d0 )          ! a procedure beside it
           end function area

           double precision function scale ( x )
              double precision x
              scale = x * half                         ! a constant of the module
           end function scale

           subroutine describe ( p, w )
              integer p, i
              double precision w, buffer ( 3 ), norm
              external norm
              do i = 1, 3
                 buffer ( i ) = w * i
              end do
              ! norm is the library's, outside the module
              write ( p, '(a,i2,2f8.2)' ) 'shape ', sides, area ( w, w ), norm ( buffer, 3 )
           end subroutine describe
        end module shapes
        """;

    private const string ShapeUsers =
        """
        ! Stands before its module among the files, and has an AREA of its own.
        subroutine mods ( log )
           use shapes, only: describe, surface => area, sides
           character*(*) log
           integer p
           double precision area
           external area
           p = 22
           open ( p, file=log, status='new' )
           call describe ( p, 3.0d0 )
           write ( p, '(a,f8.2,i2,f8.2)' ) 'both  ', surface ( 2.0d0, 3.0d0 ), sides, area ( 2.0d0 )
           call whole ( p )
           close ( p )
        end subroutine mods

        subroutine whole ( p )
           use shapes
           integer p
           write ( p, '(a,2f8.2)' ) 'whole ', area ( 1.0d0, 4.0d0 ), scale ( 8.0d0 )
        end subroutine whole

        double precision function area ( w )
           double precision w
           area = -w
        end function area

        double precision function norm ( v, n )
           integer n, i
           double precision v ( n )
           norm = 0.0d0
           do i = 1, n
              norm = norm + v ( i ) * v ( i )
           end do
           norm = sqrt ( norm )
        end function norm
        """;

    private const string Grid =
        """
        ! Two modules, the second using the first, with buffers and saved state.
        module grid
           implicit none
           integer, parameter :: cells = 300
        contains
           double precision function total ( seed )
              double precision seed, work ( cells )
              integer i
              do i = 1, cells
                 work ( i ) = seed + i
              end do
              call smooth ( work, cells )
              total = 0.0d0
              do i = 1, cells
                 total = total + work ( i )
              end do
           end function total

           integer function counted ( )
              integer n
              save n
              data n / 0 /
              n = n + 1
              counted = n
           end function counted

           subroutine label ( text, p )
              character*(*) text
              integer p
              write ( p, '(3a,i3)' ) '[', text, ']', len ( text )
           end subroutine label
        end module grid

        module report
           use grid, only: cells, sum_of => total, label
           implicit none
        contains
           subroutine show ( p )
              integer p
              double precision copy ( cells ), total
              external total
              integer i
              do i = 1, cells
                 copy ( i ) = i
              end do
              call smooth ( copy, cells )
              ! total is the library's here, sum_of the first module's
              write ( p, '(a,3f12.2)' ) 'show  ', sum_of ( 1.0d0 ), total ( copy, cells ), copy ( cells )
              call label ( 'grid', p )
           end subroutine show
        end module report
        """;

    private const string GridUsers =
        """
        subroutine grids ( log )
           use report
           use grid, only: counted
           character*(*) log
           integer p, k
           p = 23
           open ( p, file=log, status='new' )
           call show ( p )
           k = counted ( ) + counted ( ) + counted ( )
           write ( p, '(a,2i4)' ) 'count ', k, cells
           call label ( 'a longer text', p )
           close ( p )
        end subroutine grids

        subroutine smooth ( v, n )
           integer n, i
           double precision v ( n ), old ( 400 )
           do i = 1, n
              old ( i ) = v ( i )
           end do
           do i = 2, n - 1
              v ( i ) = ( old ( i - 1 ) + old ( i ) + old ( i + 1 ) ) / 3.0d0
           end do
        end subroutine smooth

        double precision function total ( v, n )
           integer n, i
           double precision v ( n ), twice ( 400 )
           total = 0.0d0
           do i = 1, n
              twice ( i ) = 2.0d0 * v ( i )
              total = total + twice ( i )
           end do
        end function total
        """;

    private static readonly string[] ExpectedOfShapes =
    [
        "shape  4    9.00   11.22",
        "both      6.00 4   -2.00",
        "whole     4.00    4.00",
    ];

    private static readonly string[] ExpectedOfGrid =
    [
        "show      45450.00    90300.00      300.00",
        "[grid]  4",
        "count    6 300",
        "[a longer text] 13",
    ];

    private readonly LoggedTranslation _translation = new();

    public void Dispose() => _translation.Dispose();

    [Fact]
    public void Run_WhenAModuleHasProceduresOfItsOwn_ShouldWriteWhatTheReferenceCompilersProgramWrites()
    {
        // Arrange
        _translation.Add("a_mods.f90", ShapeUsers);

        // Act
        var lines = _translation.Run("shapes.f90", Shapes, "MODS");

        // Assert
        lines.ShouldBe(ExpectedOfShapes);
    }

    [Fact]
    public void Run_WhenAModuleHasProceduresOfItsOwn_ShouldWriteThemIntoTheModulesClassAndCallThemThroughIt()
    {
        // Arrange
        _translation.Add("a_mods.f90", ShapeUsers);

        // Act
        _translation.Run("shapes.f90", Shapes, "MODS");
        var module = Read("Modules.SHAPES.g.cs");
        var area = Read("Modules.SHAPES.AREA.g.cs");
        var library = Read("Core.g.cs");
        var users = Read("MODS.g.cs");

        // Assert: the module is a class one of which is made with its
        // library, and has what its procedures take from the library.
        module.ShouldContain("public sealed unsafe partial class SHAPES");
        module.ShouldContain("internal SHAPES(Core library)");
        module.ShouldContain("public const int SIDES = 4;");
        library.ShouldContain("_SHAPES = new Modules.SHAPES(this);");
        library.ShouldContain("public Modules.SHAPES SHAPES => _SHAPES;");

        // Its procedure stands in the module's class, inside the
        // library's.
        area.ShouldContain("public unsafe partial class Core");
        area.ShouldContain("    public static partial class Modules");
        area.ShouldContain("        public unsafe partial class SHAPES");

        // And the library has a procedure of the same name, which is
        // another: each is called where it is meant.
        File.Exists(Path.Combine(_translation.Output, "Example.Toolkit", "Generated", "Core", "AREA.g.cs")).ShouldBeTrue();
        users.ShouldContain("_SHAPES.");
    }

    [Fact]
    public void Run_WhenModulesHaveBuffersAndStateAndOneUsesTheOther_ShouldWriteWhatTheReferenceCompilersProgramWrites()
    {
        // Arrange
        _translation.Add("a_grids.f90", GridUsers);

        // Act
        var lines = _translation.Run("grid.f90", Grid, "GRIDS");
        var library = Read("Core.g.cs");
        var show = Read("Modules.REPORT.SHOW.g.cs");

        // Assert
        lines.ShouldBe(ExpectedOfGrid);

        // The buffers of the deepest chain of calls lie one after
        // another in the library's region, which the modules share: a
        // procedure of the second module, one of the first, and one of
        // the library, 2400, 2400 and 3200 bytes. The library's TOTAL and
        // the module's are told apart, or the region would be smaller
        // and two of them would lie over each other.
        library.ShouldContain(", 8000, 8000, ");

        // And a procedure of a module reaches the others by what does
        // their work, past the entry that looks for the arena.
        show.ShouldContain("_library._SMOOTH_core(");
        show.ShouldContain("_library._GRID._TOTAL_core(");
        show.ShouldContain("_library._TOTAL_core(");
    }

    [Theory]
    [InlineData(
        "module m|contains|subroutine s|common /c/ x|x = 1.0|end subroutine s|end module m",
        "is a procedure of a module and names a common block, which is not handled yet.")]
    [InlineData(
        "module m|contains|subroutine s|end subroutine s|end module m|subroutine u|use m|call other ( s )|end subroutine u|subroutine other ( f )|external f|call f|end subroutine other",
        "a procedure passed as an argument that is a module's")]
    [InlineData(
        "module m|contains|subroutine s|call t|contains|subroutine t|end subroutine t|end subroutine s|end module m",
        "A procedure of the module M has procedures of its own after CONTAINS, which is not handled yet.")]
    [InlineData(
        "module m|contains|character*4 function f ( )|f = 'abcd'|end function f|end module m|subroutine u|use m|character*4 c|c = f ( )|end subroutine u",
        "F of the module M gives text, which is not handled yet for a function of a module.")]
    [InlineData(
        "module m|integer :: count|contains|subroutine s|end subroutine s|end module m",
        "COUNT of the module M is no named constant; a variable of a module is not handled yet.")]
    public void Translate_WhenAModuleWithProceduresHasWhatIsNotHandledYet_ShouldSayWhat(string body, string expected)
    {
        // Act
        var result = _translation.Translate("try.f90", body.Replace('|', '\n') + "\n");

        // Assert
        result.Messages.Where(message => message.IsError).ShouldContain(message => message.Text.Contains(expected, StringComparison.Ordinal));
    }

    private string Read(string name) => File.ReadAllText(Path.Combine(_translation.Output, "Example.Toolkit", "Generated", "Core", name));
}
