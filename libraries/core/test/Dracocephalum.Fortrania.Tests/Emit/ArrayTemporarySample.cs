namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// A program unit whose statements over arrays want memory of their own
/// for a while: a section stored to from another section of itself, or
/// from an array it shares storage with; what <c>TRANSFER</c> gives,
/// passed to a procedure and stored to an array; and arrays written out,
/// stored and passed. What the tests expect of it is what the reference
/// compiler's program wrote for the same text, line for line; each
/// expected line is followed here by a bar.
/// </summary>
internal static class ArrayTemporarySample
{
    public const string Source =
        """
              SUBROUTINE TMPS ( LOG )
              CHARACTER*(*) LOG
              DOUBLE PRECISION S ( 9 ), B ( 4, 4 ), E ( 6 ), F ( 6 ), ZERO
              DOUBLE PRECISION RWORK ( 8 ), V ( 3 )
              COMPLEX*16 R ( 2 )
              REAL SW ( 4 )
              COMPLEX C ( 2 )
              INTEGER I, J, K ( 6 ), N, P
              LOGICAL ASKED
              PARAMETER ( ZERO = 0.0D0 )
              INTRINSIC TRANSFER
              EQUIVALENCE ( E ( 3 ), F ( 1 ) )
              P = 22
              OPEN ( P, FILE=LOG, STATUS='NEW' )
              DO 10 I = 1, 9
                 S ( I ) = I
           10 CONTINUE
              DO 30 J = 1, 4
                 DO 20 I = 1, 4
                    B ( I, J ) = 10*I + J
           20    CONTINUE
           30 CONTINUE
              DO 40 I = 1, 6
                 K ( I ) = I
                 E ( I ) = I
           40 CONTINUE
              DO 50 I = 1, 8
                 RWORK ( I ) = I
           50 CONTINUE
              S ( 2:5 ) = S ( 1:4 )
              S ( 6:9 ) = S ( 9:6:-1 ) + S ( 6:9 )
              B ( 1:3, 2 ) = B ( 2, 1:3 )
              B ( 2:4, 2:4 ) = B ( 1:3, 1:3 )
              DO 60 I = 1, 2
                 K ( I+1:I+3 ) = K ( I:I+2 ) * 2
           60 CONTINUE
              F ( 1:4 ) = E ( 1:4 )
              WRITE ( P, '(9F6.1)' ) S
              WRITE ( P, '(4F6.1)' ) B
              WRITE ( P, '(6I5)' ) K
              WRITE ( P, '(6F6.1)' ) E
              N = 3
              CALL SHOW ( P, N,
             $   TRANSFER ( RWORK ( 1:2*N ), (/ (ZERO, ZERO) /), N ) )
              WRITE ( P, '(8F6.1)' ) RWORK
              ASKED = .TRUE.
              IF ( ASKED ) CALL SHOW ( P, 2,
             $   TRANSFER ( RWORK ( 5:8 ), (/ (ZERO, ZERO) /), 2 ) )
              R = TRANSFER ( RWORK ( 3:6 ), (/ (ZERO, ZERO) /), 2 )
              WRITE ( P, '(4F6.1)' ) R
              SW ( 1:4 ) = (/ 1.5, -2.5, 3.5, -4.5 /)
              C = TRANSFER ( SW, C, 2 )
              WRITE ( P, '(4F6.1)' ) C
              V = (/ ZERO, S ( 2 ), 2.0D0*N /)
              V ( 1:3 ) = V ( 3:1:-1 ) + (/ 1.0D0, 2.0D0, 3.0D0 /)
              WRITE ( P, '(3F6.1)' ) V
              CALL TOTAL ( P, 4, (/ 1, N, N*2, K ( 2 ) /) )
              CLOSE ( P )
              END

              SUBROUTINE SHOW ( P, N, Y )
              INTEGER P, N, I
              COMPLEX*16 Y ( * )
              WRITE ( P, '(6F6.1)' ) ( Y ( I ), I = 1, N )
              DO 10 I = 1, N
                 Y ( I ) = ( 0.0D0, -1.0D0 )
           10 CONTINUE
              END

              SUBROUTINE TOTAL ( P, N, M )
              INTEGER P, N, M ( * ), I, SUM
              SUM = 0
              DO 10 I = 1, N
                 SUM = SUM + M ( I )
           10 CONTINUE
              WRITE ( P, '(A,I6)' ) 'total', SUM
              END
        """;

    public const string ExpectedReport =
        """
           1.0   1.0   2.0   3.0   4.0  15.0  15.0  15.0  15.0|
          11.0  21.0  31.0  41.0|
          21.0  11.0  21.0  31.0|
          13.0  21.0  22.0  23.0|
          14.0  13.0  23.0  33.0|
            1    2    4    8   12    6|
           1.0   2.0   1.0   2.0   3.0   4.0|
           1.0   2.0   3.0   4.0   5.0   6.0|
           1.0   2.0   3.0   4.0   5.0   6.0   7.0   8.0|
           5.0   6.0   7.0   8.0|
           3.0   4.0   5.0   6.0|
           1.5  -2.5   3.5  -4.5|
           7.0   3.0   3.0|
        total    12|
        """;
}
