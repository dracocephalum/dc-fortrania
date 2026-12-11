using Dracocephalum.Fortrania.Syntax;
using Shouldly;
using static Dracocephalum.Fortrania.Tests.Syntax.SyntaxRenderer;

namespace Dracocephalum.Fortrania.Tests.Syntax;

public class StatementParserTests
{
    [Theory]
    [InlineData("INTEGER I", "Integer: I")]
    [InlineData("INTEGER I, J, K", "Integer: I, J, K")]
    [InlineData("DOUBLE PRECISION STATE ( 6 )", "DoublePrecision: STATE(6)")]
    [InlineData("DOUBLE PRECISION XFORM ( 6, 6 ), LT", "DoublePrecision: XFORM(6, 6), LT")]
    [InlineData("INTEGER CELL ( LBCELL:* )", "Integer: CELL(LBCELL:*)")]
    [InlineData("REAL A ( * ), B ( 0:N-1, 2 )", "Real: A(*), B(0:(Subtract N 1), 2)")]
    [InlineData("LOGICAL FIRST", "Logical: FIRST")]
    [InlineData("COMPLEX Z", "Complex: Z")]
    [InlineData("REAL*8 X", "Real*8: X")]
    [InlineData("INTEGERI", "Integer: I")]
    public void Parse_WhenStatementDeclaresNumbers_ShouldReturnTypeAndEntities(string text, string expected)
    {
        // Act
        var statement = Parse(text);

        // Assert
        Render(statement).ShouldBe(expected);
    }

    [Theory]
    [InlineData("INTEGER :: I, J", "Integer: I, J")]
    [InlineData("DOUBLE PRECISION :: A ( LDA, * ), W ( 0:N )", "DoublePrecision: A(LDA, *), W(0:N)")]
    [InlineData("INTEGER, INTENT ( IN ) :: K, LDA", "Integer: K, LDA")]
    [InlineData("COMPLEX*16, INTENT ( IN OUT ) :: Z ( * )", "Complex*16: Z(*)")]
    [InlineData("LOGICAL, INTENT(OUT) :: DONE", "Logical: DONE")]
    [InlineData("REAL, EXTERNAL :: SLAMCH, SNRM2", "Real: SLAMCH, SNRM2 [external]")]
    [InlineData("INTEGER, SAVE :: CALLS", "Integer: CALLS [saved]")]
    [InlineData("REAL, DIMENSION ( 3, 3 ) :: R, S ( 2 ), T", "Real: R(3, 3), S(2), T(3, 3)")]
    [InlineData("INTEGER, PARAMETER :: N = 6, M = N + 1", "Integer: N, M [N=6, M=(Add N 1)]")]
    [InlineData("DOUBLE PRECISION, PARAMETER, DIMENSION ( 2 ) :: P = 1.0D0", "DoublePrecision: P(2) [P=1.0D0]")]
    [InlineData("CHARACTER*8, INTENT ( IN ) :: NAME", "Character*8: NAME")]
    [InlineData("CHARACTER ( LEN = * ), INTENT ( IN ) :: NAME", "Character*(*): NAME")]
    [InlineData("CHARACTER :: UPLO, TAG*4", "Character: UPLO, TAG*4")]
    [InlineData("EXTERNAL :: XERBLA, SGEMM", "EXTERNAL XERBLA, SGEMM")]
    public void Parse_WhenADeclarationHasAttributesAndTwoColons_ShouldSayOfEachNameWhatAStatementWould(string text, string expected)
    {
        // Act
        var statement = Parse(text);

        // Assert
        Render(statement).ShouldBe(expected);
    }

    [Theory]
    [InlineData("REAL, ALLOCATABLE :: X ( : )", "The attribute ALLOCATABLE of a declaration is not translated yet.")]
    [InlineData("REAL, POINTER :: P", "The attribute POINTER of a declaration is not translated yet.")]
    [InlineData("INTEGER, INTENT ( BOTH ) :: N", "IN, OUT or INOUT is expected after INTENT.")]
    [InlineData("INTEGER :: N = 3", "N is given a value where it is declared, which is not translated yet unless it is a PARAMETER.")]
    [InlineData("INTEGER, PARAMETER :: N", "N is declared a PARAMETER and is given no value.")]
    public void Parse_WhenADeclarationWithTwoColonsCannotBeTaken_ShouldSayWhy(string text, string expected)
    {
        // Act & Assert
        Should.Throw<FortranSyntaxException>(() => Parse(text)).Message.ShouldContain(expected);
    }

    [Theory]
    [InlineData("RECURSIVE SUBROUTINE SPOTRF2 ( UPLO, N, A )", "RECURSIVE SUBROUTINE SPOTRF2(UPLO, N, A)")]
    [InlineData("recursive subroutine walk", "RECURSIVE SUBROUTINE WALK()")]
    [InlineData("SUBROUTINE RECURSIVE ( N )", "SUBROUTINE RECURSIVE(N)")]
    public void Parse_WhenASubroutineIsDeclaredRecursive_ShouldSaySo(string text, string expected)
    {
        // Act
        var statement = Parse(text);

        // Assert
        Render(statement).ShouldBe(expected);
    }

    [Theory]
    [InlineData("CHARACTER C", "Character: C")]
    [InlineData("CHARACTER*80 LINE", "Character*80: LINE")]
    [InlineData("CHARACTER*(*) NAME", "Character*(*): NAME")]
    [InlineData("CHARACTER*( LNSIZE ) LINE", "Character*LNSIZE: LINE")]
    [InlineData("CHARACTER*( N + 1 ) A, B", "Character*(Add N 1): A, B")]
    [InlineData("CHARACTER*80, A", "Character*80: A")]
    [InlineData("CHARACTER A*8, B ( 3 )*( * ), C", "Character: A*8, B(3)*(*), C")]
    [InlineData("CHARACTER*32 NAMES ( MAXN )", "Character*32: NAMES(MAXN)")]
    public void Parse_WhenStatementDeclaresCharacters_ShouldReturnLengths(string text, string expected)
    {
        // Act
        var statement = Parse(text);

        // Assert
        Render(statement).ShouldBe(expected);
    }

    [Theory]
    [InlineData("PARAMETER ( N = 3 )", "PARAMETER N=3")]
    [InlineData("PARAMETER ( N = 3, M = N * 2 )", "PARAMETER N=3, M=(Multiply N 2)")]
    [InlineData("PARAMETER ( RNAME = 'SPKEZ' )", "PARAMETER RNAME='SPKEZ'")]
    [InlineData("DIMENSION A ( 10 ), B ( 2, * )", "DIMENSION A(10), B(2, *)")]
    [InlineData("IMPLICIT NONE", "IMPLICIT NONE")]
    [InlineData("SAVE", "SAVE")]
    [InlineData("SAVE FIRST, PASS1", "SAVE FIRST, PASS1")]
    [InlineData("EXTERNAL UDFUNC, UDSTEP", "EXTERNAL UDFUNC, UDSTEP")]
    [InlineData("INTRINSIC MAX", "INTRINSIC MAX")]
    [InlineData("INCLUDE 'zzctr.inc'", "INCLUDE zzctr.inc")]
    [InlineData("INCLUDE 'it''s.inc'", "INCLUDE it's.inc")]
    public void Parse_WhenStatementIsSpecification_ShouldReturnItsParts(string text, string expected)
    {
        // Act
        var statement = Parse(text);

        // Assert
        Render(statement).ShouldBe(expected);
    }

    [Theory]
    [InlineData("DATA FIRST / .TRUE. /", "DATA FIRST / .TRUE. /")]
    [InlineData("DATA A, B / 1, 2 /", "DATA A, B / 1, 2 /")]
    [InlineData("DATA X / -1.0D0 /, Y / +2 /", "DATA X / (Minus 1.0D0) /; Y / (Plus 2) /")]
    [InlineData("DATA X / 1 / Y / 2 /", "DATA X / 1 /; Y / 2 /")]
    [InlineData("DATA V / 3 * 0.0D0 /", "DATA V / 3*0.0D0 /")]
    [InlineData("DATA V / N * -1 /", "DATA V / N*(Minus 1) /")]
    [InlineData("DATA NAMES / 'A/B', 'C' /", "DATA NAMES / 'A/B', 'C' /")]
    [InlineData("DATA A(1), S(2:3) / ZERO, 'ab' /", "DATA A[1], S<2:3> / ZERO, 'ab' /")]
    [InlineData("DATA ( A(I), I = 1, 3 ) / 1, 2, 3 /", "DATA (A[I], I=1..3) / 1, 2, 3 /")]
    [InlineData("DATA ( A(I), B(I), I = 1, N, 2 ) / 4 * 0 /", "DATA (A[I], B[I], I=1..N step 2) / 4*0 /")]
    [InlineData("DATA ( ( M(I,J), I = 1, 2 ), J = 1, 2 ) / 4 * 1 /", "DATA ((M[I, J], I=1..2), J=1..2) / 4*1 /")]
    [InlineData("EQUIVALENCE ( A, B )", "EQUIVALENCE A = B")]
    [InlineData("EQUIVALENCE ( A(1), B, C ), ( S(1:1), T )", "EQUIVALENCE A[1] = B = C; S<1:1> = T")]
    public void Parse_WhenStatementIsDataOrEquivalence_ShouldReturnItsParts(string text, string expected)
    {
        // Act
        var statement = Parse(text);

        // Assert
        Render(statement).ShouldBe(expected);
    }

    [Theory]
    [InlineData("DATA X")]
    [InlineData("DATA X / 1")]
    [InlineData("DATA X / /")]
    [InlineData("DATA / 1 /")]
    [InlineData("DATA X / 1 + 2 /")]
    [InlineData("DATA X / ( 1.0, Y ) /")]
    [InlineData("DATA ( I = 1, 3 ) / 3 * 0 /")]
    [InlineData("DATA ( A(I), I = 1 ) / 1 /")]
    [InlineData("EQUIVALENCE ( A )")]
    [InlineData("EQUIVALENCE A, B")]
    [InlineData("INTEGER")]
    [InlineData("INTEGER I,")]
    [InlineData("INTEGER A ( 3")]
    [InlineData("INTEGER X / 5 /")]

    [InlineData("CHARACTER* NAME")]
    [InlineData("PARAMETER ( N 3 )")]
    [InlineData("INCLUDE ZZCTR")]
    public void Parse_WhenStatementIsMalformedOrUnsupported_ShouldThrowWithTheStatementLine(string text)
    {
        // Act & Assert
        var exception = Should.Throw<FortranSyntaxException>(() => Parse(text));
        exception.Line.ShouldBe(7);
    }

    [Fact]
    public void Parse_WhenKindHasNoParserYet_ShouldThrow()
    {
        // Arrange: a FORMAT statement is told from its text before the
        // lexer reads it, and is the one kind that never comes here.
        var statement = Lexer.Tokenize(new FixedFormStatement(null, "FORMAT", 7, [], []));

        // Act & Assert
        Should.Throw<FortranSyntaxException>(() => StatementParser.Parse(statement, StatementKind.Format));
    }

    private static Statement Parse(string text)
    {
        var statement = Lexer.Tokenize(new FixedFormStatement(null, text, 7, [], []));
        return StatementParser.Parse(statement, StatementClassifier.Classify(statement, startsProgramUnit: false));
    }
}
