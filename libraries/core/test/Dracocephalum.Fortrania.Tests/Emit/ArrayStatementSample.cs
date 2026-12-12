namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// A program unit of statements over arrays: sections set to one value,
/// to expressions of sections and to a function's value, a whole array
/// set to a section of two dimensions, a column set to an element times a
/// row, sections that run by twos and backwards, and one behind a label.
/// What the tests expect of it is what the reference compiler's program
/// wrote for the same text, line for line; each expected line is followed
/// here by a bar.
/// </summary>
internal static class ArrayStatementSample
{
    public const string Source =
        """
              SUBROUTINE ARRS ( LOG )
              CHARACTER*(*) LOG
              INTEGER N, I, J, K, P, IWORK ( 8 ), BUMP
              PARAMETER ( N = 5 )
              DOUBLE PRECISION WORK ( 12 ), Z ( 2*N, N+1 ), S ( N ), H ( 2, 3 )
              DOUBLE PRECISION A ( 6, 6 ), B ( 6, 6 ), QC ( 4, 4 ), L ( 0:3 )
              DOUBLE PRECISION ZERO
              CHARACTER*3 C ( 4 ), D
              LOGICAL WANTZ
              PARAMETER ( ZERO = 0.0D0 )
              EXTERNAL BUMP
              P = 22
              OPEN ( P, FILE=LOG, STATUS='NEW' )
              DO 10 I = 1, 12
                 WORK ( I ) = I
           10 CONTINUE
              DO 20 I = 1, 8
                 IWORK ( I ) = I
           20 CONTINUE
              DO 40 J = 1, N+1
                 DO 30 I = 1, 2*N
                    Z ( I, J ) = 10*J + I
           30    CONTINUE
           40 CONTINUE
              DO 60 J = 1, 6
                 DO 50 I = 1, 6
                    B ( I, J ) = 100*I + J
                    A ( I, J ) = I + 0.5D0*J
           50    CONTINUE
           60 CONTINUE
              DO 80 J = 1, 4
                 DO 70 I = 1, 4
                    QC ( I, J ) = I*J
           70    CONTINUE
           80 CONTINUE
              IWORK ( 1:3 ) = 0
              WORK ( 1:7 ) = 0
              K = 3
              WORK ( K+5:K+2*3 ) = ZERO
              S ( 1:N ) = ZERO
              S ( K+1:N ) = 7.5D0
              WANTZ = .TRUE.
              IF ( WANTZ ) Z ( 1:N*2, K+1:N ) = ZERO
              Z ( 2:4, 1 ) = Z ( 2:4, 1 ) + Z ( 2:4, 2 )
              Z ( 2:4, 2 ) = Z ( 5:7, 3 )
              Z ( 1:K-1, 6 ) = 0
              H = B ( K-1:K, K-2:K )
              A ( 2:5, 1 ) = A ( 2, 1 )*QC ( 1, 1:4 )
              A ( 1:6:2, 3 ) = -A ( 2:4, 4 ) + ABS ( B ( 1:3, 2 ) )
              A ( 6:4:-1, 6 ) = B ( 1:3, 1 )
              WRITE ( P, '(8I4)' ) IWORK
              WRITE ( P, '(6F8.2)' ) WORK
              WRITE ( P, '(5F8.2)' ) S
              WRITE ( P, '(10F7.1)' ) ( ( Z ( I, J ), I = 1, 2*N ), J = 1, N+1 )
              WRITE ( P, '(6F8.1)' ) H
              WRITE ( P, '(6F9.2)' ) ( ( A ( I, J ), I = 1, 6 ), J = 1, 6 )
              S = 2.0D0
              S ( 2:N ) = S ( 2:N ) * BUMP ( K )
              S ( 1:N-1 ) = S ( 2:N ) + S ( N )
              WRITE ( P, '(5F8.2,I4)' ) S, K
              L = 1.5D0
              L ( 0:1 ) = L ( 2:3 ) + 1.0D0
              L ( :0 ) = 9.0D0
              L ( 3: ) = L ( 0 )
              WRITE ( P, '(4F8.2)' ) L
              C = 'ab'
              D = 'pbr'
              C ( 2:3 ) = 'xyz'
              GO TO 90
              C ( 1:4 ) = 'no'
           90 C ( 4:4 ) = D ( 2:2 ) // 'q'
              WRITE ( P, '(4(A,1X))' ) C
              CLOSE ( P )
              END

              INTEGER FUNCTION BUMP ( K )
              INTEGER K
              K = K + 1
              BUMP = K
              END
        """;

    public const string ExpectedReport =
        """
           0   0   0   4   5   6   7   8|
            0.00    0.00    0.00    0.00    0.00    0.00|
            0.00    0.00    0.00   10.00   11.00   12.00|
            0.00    0.00    0.00    7.50    7.50|
           11.0   34.0   36.0   38.0   15.0   16.0   17.0   18.0   19.0   20.0|
           21.0   35.0   36.0   37.0   25.0   26.0   27.0   28.0   29.0   30.0|
           31.0   32.0   33.0   34.0   35.0   36.0   37.0   38.0   39.0   40.0|
            0.0    0.0    0.0    0.0    0.0    0.0    0.0    0.0    0.0    0.0|
            0.0    0.0    0.0    0.0    0.0    0.0    0.0    0.0    0.0    0.0|
            0.0    0.0   63.0   64.0   65.0   66.0   67.0   68.0   69.0   70.0|
           201.0   301.0   202.0   302.0   203.0   303.0|
             1.50     2.50     5.00     7.50    10.00     6.50|
             2.00     3.00     4.00     5.00     6.00     7.00|
            98.00     3.50   197.00     5.50   296.00     7.50|
             3.00     4.00     5.00     6.00     7.00     8.00|
             3.50     4.50     5.50     6.50     7.50     8.50|
             4.00     5.00     6.00   301.00   201.00   101.00|
           16.00   16.00   16.00   16.00    8.00   4|
            9.00    2.50    1.50    9.00|
        ab  xyz xyz bq |
        """;
}
