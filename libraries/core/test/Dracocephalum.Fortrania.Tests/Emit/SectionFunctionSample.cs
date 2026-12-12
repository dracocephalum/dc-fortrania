namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// A program unit that asks for the largest and the smallest of sections
/// of arrays and for where they stand: with several that are the largest,
/// with no elements at all, with values that are no numbers, over
/// sections that run by twos, backwards and along a row. What the tests
/// expect of it is what the reference compiler's program wrote for the
/// same text, line for line; each expected line is followed here by a
/// bar.
/// </summary>
internal static class SectionFunctionSample
{
    public const string Source =
        """
              SUBROUTINE SECS ( LOG )
              CHARACTER*(*) LOG
              DOUBLE PRECISION X ( 6 ), Q ( 3, 3 ), W ( 0:4 ), NAN, ZERO
              REAL R ( 4 )
              INTEGER K ( 5 ), N, P, I, PLACE
              INTRINSIC MAXLOC, MINLOC
              DATA X / 1.0D0, 5.0D0, 3.0D0, 5.0D0, -2.0D0, -2.0D0 /
              DATA K / 4, 9, 9, -7, -7 /
              DATA R / 1.5, -0.0, 0.0, 1.5 /
              P = 22
              OPEN ( P, FILE=LOG, STATUS='NEW' )
              ZERO = 0.0D0
              NAN = ZERO / ZERO
              N = 0
              WRITE ( P, '(A,4I4)' ) 'ties   ', MAXLOC ( X ( 1:6 ), 1 ),
             $   MINLOC ( X ( 1:6 ), 1 ), MAXLOC ( K ( 1:5 ), 1 ),
             $   MINLOC ( K ( 1:5 ), 1 )
              WRITE ( P, '(A,2F6.1,2I4)' ) 'values ', MAXVAL ( X ( 1:6 ) ),
             $   MINVAL ( X ( 1:6 ) ), MAXVAL ( K ( 1:5 ) ),
             $   MINVAL ( K ( 1:5 ) )
              WRITE ( P, '(A,2I4)' ) 'part   ', MAXLOC ( X ( 3:6 ), 1 ),
             $   MINLOC ( X ( 2:4 ), 1 )
              WRITE ( P, '(A,2I4,F6.1)' ) 'step   ', MAXLOC ( X ( 1:6:2 ), 1 ),
             $   MINLOC ( X ( 6:1:-1 ), 1 ), MAXVAL ( X ( 1:6:2 ) )
              WRITE ( P, '(A,3I4)' ) 'empty  ', MAXLOC ( X ( 1:N ), 1 ),
             $   MINLOC ( X ( 1:N ), 1 ), MAXLOC ( K ( 1:N ), 1 )
              WRITE ( P, '(A,2ES12.4,2I12)' ) 'none   ', MAXVAL ( X ( 1:N ) ),
             $   MINVAL ( X ( 1:N ) ), MAXVAL ( K ( 1:N ) ),
             $   MINVAL ( K ( 1:N ) )
              WRITE ( P, '(A,2ES12.4)' ) 'none r ', MAXVAL ( R ( 1:N ) ),
             $   MINVAL ( R ( 1:N ) )
              WRITE ( P, '(A,2I4,2F6.1)' ) 'zeros  ', MAXLOC ( R ( 2:3 ), 1 ),
             $   MINLOC ( R ( 2:3 ), 1 ), MAXVAL ( R ( 2:3 ) ),
             $   MINVAL ( R ( 2:3 ) )
              WRITE ( P, '(A,3I4)' ) 'whole  ', MAXLOC ( K, 1 ), MAXVAL ( K ),
             $   MINLOC ( X, 1 )
              DO 10 I = 0, 4
                 W ( I ) = 10 - ( I - 3 )**2
           10 CONTINUE
              PLACE = MAXLOC ( W, 1 )
              WRITE ( P, '(A,2I4,F6.1)' ) 'bounds ', PLACE,
             $   MAXLOC ( W ( 2: ), 1 ), ABS ( MAXVAL ( W ( :2 ) ) )
              X ( 2 ) = NAN
              WRITE ( P, '(A,2I4,2F6.1)' ) 'nan mid', MAXLOC ( X ( 1:6 ), 1 ),
             $   MINLOC ( X ( 1:6 ), 1 ), MAXVAL ( X ( 1:6 ) ),
             $   MINVAL ( X ( 1:6 ) )
              X ( 1 ) = NAN
              WRITE ( P, '(A,2I4,2F6.1)' ) 'nan 1st', MAXLOC ( X ( 1:6 ), 1 ),
             $   MINLOC ( X ( 1:6 ), 1 ), MAXVAL ( X ( 1:6 ) ),
             $   MINVAL ( X ( 1:6 ) )
              X ( 3:6 ) = NAN
              WRITE ( P, '(A,2I4,2F6.1)' ) 'all nan', MAXLOC ( X ( 1:6 ), 1 ),
             $   MINLOC ( X ( 1:6 ), 1 ), MAXVAL ( X ( 1:6 ) ),
             $   MINVAL ( X ( 1:6 ) )
              Q ( 1:3, 1 ) = 1.0D0
              Q ( 1:3, 2 ) = 2.0D0
              Q ( 1:3, 3 ) = 3.0D0
              Q ( 2, 2 ) = 7.0D0
              WRITE ( P, '(A,I4,F6.1,I4)' ) 'row    ',
             $   MAXLOC ( Q ( 2, 1:3 ), 1 ),
             $   MAXVAL ( Q ( 2, 1:3 ) ), MAXLOC ( Q ( 1:3, 3 ), 1 )
              IF ( MAXVAL ( Q ( 2, 1:3 ) ) .GT. 5.0D0 ) THEN
                 WRITE ( P, '(A)' ) 'in a condition'
              END IF
              Q ( 1:3, 1 ) = Q ( 1:3, 2 ) / MAXVAL ( Q ( 1:3, 2 ) )
              WRITE ( P, '(A,3F8.4)' ) 'scaled ', Q ( 1:3, 1 )
              CLOSE ( P )
              END
        """;

    public const string ExpectedReport =
        """
        ties      2   5   2   4|
        values    5.0  -2.0   9  -7|
        part      2   2|
        step      2   1   3.0|
        empty     0   0   0|
        none    -1.7977+308  1.7977+308 -2147483648  2147483647|
        none r  -3.4028E+38  3.4028E+38|
        zeros     1   1  -0.0  -0.0|
        whole     2   9   5|
        bounds    4   2   9.0|
        nan mid   4   5   5.0  -2.0|
        nan 1st   4   5   5.0  -2.0|
        all nan   1   1   NaN   NaN|
        row       2   7.0   1|
        in a condition|
        scaled   0.2857  1.0000  0.2857|
        """;
}
