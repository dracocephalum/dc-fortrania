namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Program units that connect files and transfer records: unformatted, by
/// number and in sequence, and text by number, and a file of the other
/// byte order. The results the tests expect of them are those the reference
/// compiler gives for the same text.
/// </summary>
internal static class RecordSample
{
    public const string Source =
        """
              SUBROUTINE RECS ( NAME, OUT, WORD, VALS )
              CHARACTER*(*) NAME, WORD
              INTEGER OUT ( * ), UNIT, IOS, I, N, IA ( 4 ), IB ( 4 )
              DOUBLE PRECISION VALS ( 2 ), D ( 2 )
              LOGICAL EX, OP, NMD
              CHARACTER*255 FOUND
              INTEGER RECLEN
              PARAMETER ( RECLEN = 32 )

              UNIT = 11
              INQUIRE ( FILE=NAME, EXIST=EX, OPENED=OP, NUMBER=N, IOSTAT=IOS )
              OUT ( 1 ) = IOS
              IF ( EX ) OUT ( 1 ) = OUT ( 1 ) + 1
              IF ( OP ) OUT ( 1 ) = OUT ( 1 ) + 10
              OUT ( 2 ) = N

              OPEN ( UNIT=UNIT, FILE=NAME, STATUS='NEW', ACCESS='DIRECT',
             .       RECL=RECLEN, IOSTAT=IOS )
              OUT ( 3 ) = IOS

              D ( 1 ) = 1.5D0
              D ( 2 ) = -2.25D0
              DO I = 1, 4
                 IA ( I ) = 6 + I
              END DO
              WRITE ( UNIT, REC=2, IOSTAT=IOS ) 'ABCDEFGH', D, IA ( 2 )
              OUT ( 4 ) = IOS
              WRITE ( UNIT, REC=4 ) ( IA ( I ), I = 4, 1, -1 ),
             .                      D ( 1 ) + D ( 2 )

              READ ( UNIT, REC=2, IOSTAT=IOS ) WORD ( 1:8 ), VALS, OUT ( 5 )
              OUT ( 6 ) = IOS
              READ ( UNIT=UNIT, REC=4 ) IB, VALS ( 2 )
              DO I = 1, 4
                 OUT ( 6 + I ) = IB ( I )
              END DO
              READ ( UNIT, REC=3, IOSTAT=IOS ) IB
              OUT ( 11 ) = IOS
              OUT ( 12 ) = IB ( 1 )
              READ ( UNIT, REC=9, IOSTAT=IOS ) IB
              OUT ( 13 ) = IOS
              READ ( UNIT, REC=2, IOSTAT=IOS ) IA, IA, IA
              OUT ( 14 ) = IOS
              WRITE ( UNIT, REC=5, IOSTAT=IOS ) IA, IA, IA
              OUT ( 15 ) = IOS

              INQUIRE ( UNIT=UNIT, OPENED=OP, NAMED=NMD, NAME=FOUND, NUMBER=N )
              OUT ( 16 ) = 0
              IF ( OP ) OUT ( 16 ) = OUT ( 16 ) + 1
              IF ( NMD ) OUT ( 16 ) = OUT ( 16 ) + 10
              IF ( FOUND .EQ. NAME ) OUT ( 16 ) = OUT ( 16 ) + 100
              OUT ( 17 ) = N
              INQUIRE ( FILE=NAME, EXIST=EX, OPENED=OP, NUMBER=N )
              OUT ( 18 ) = 0
              IF ( EX ) OUT ( 18 ) = OUT ( 18 ) + 1
              IF ( OP ) OUT ( 18 ) = OUT ( 18 ) + 10
              OUT ( 19 ) = N

              CLOSE ( UNIT, STATUS='DELETE', IOSTAT=IOS )
              OUT ( 20 ) = IOS
              INQUIRE ( FILE=NAME, EXIST=EX )
              OUT ( 21 ) = 0
              IF ( EX ) OUT ( 21 ) = 1
              OPEN ( UNIT=UNIT, FILE=NAME, STATUS='OLD', IOSTAT=IOS )
              OUT ( 22 ) = IOS
              INQUIRE ( UNIT=UNIT, OPENED=OP, NUMBER=N )
              OUT ( 23 ) = N
              IF ( OP ) OUT ( 23 ) = 1
              REWIND ( UNIT, IOSTAT=IOS )
              OUT ( 24 ) = IOS
              END

              SUBROUTINE SEQS ( NAME, OUT )
              CHARACTER*(*) NAME
              INTEGER OUT ( * ), IOS, I, J
              DOUBLE PRECISION D ( 3 ), E ( 3 )
              CHARACTER*5 C

              OPEN ( 13, FILE=NAME, FORM='UNFORMATTED', STATUS='NEW' )
              D ( 1 ) = 1.5D0
              D ( 2 ) = -2.25D0
              D ( 3 ) = 3.0D0
              WRITE ( 13 ) 42, D, 'HELLO'
              WRITE ( 13 )
              WRITE ( 13, IOSTAT=IOS ) 7
              OUT ( 1 ) = IOS

              REWIND ( 13 )
              READ ( 13, IOSTAT=IOS ) I, E, C
              OUT ( 2 ) = IOS
              OUT ( 3 ) = I
              OUT ( 4 ) = 0
              IF ( E ( 2 ) .EQ. D ( 2 ) .AND. C .EQ. 'HELLO' ) OUT ( 4 ) = 1
              READ ( 13, IOSTAT=IOS ) I
              OUT ( 5 ) = IOS
              READ ( 13, IOSTAT=IOS ) I, J
              OUT ( 6 ) = IOS
              OUT ( 7 ) = I
              READ ( 13, IOSTAT=IOS ) I
              OUT ( 8 ) = IOS
              READ ( 13, IOSTAT=IOS ) I
              OUT ( 9 ) = IOS
              BACKSPACE ( 13, IOSTAT=IOS )
              OUT ( 10 ) = IOS
              BACKSPACE ( 13 )
              READ ( 13, IOSTAT=IOS ) J
              OUT ( 11 ) = IOS
              OUT ( 12 ) = J

              REWIND ( 13 )
              READ ( 13 )
              WRITE ( 13 ) 99
              READ ( 13, IOSTAT=IOS ) I
              OUT ( 13 ) = IOS
              BACKSPACE ( 13 )
              BACKSPACE ( 13 )
              READ ( 13, IOSTAT=IOS ) I
              OUT ( 14 ) = IOS
              OUT ( 15 ) = I
              READ ( 13, IOSTAT=IOS ) I
              OUT ( 16 ) = IOS
              CLOSE ( 13, STATUS='DELETE' )
              END

              SUBROUTINE FDIR ( NAME, OUT, WORD )
              CHARACTER*(*) NAME, WORD
              INTEGER OUT ( * ), IOS, I, J, N

              OPEN ( 14, FILE=NAME, ACCESS='DIRECT', FORM='FORMATTED',
             .       RECL=8, STATUS='NEW' )
              WRITE ( 14, '(I3)', REC=3, IOSTAT=IOS ) 42
              OUT ( 1 ) = IOS
              WRITE ( 14, '(A)', REC=1 ) 'ABCDEFGH'
              N = 5
              WRITE ( 14, '(I2,/,I2)', REC=N ) 11, 22
              WRITE ( 14, '()', REC=N+2 )

              READ ( 14, '(I3)', REC=3, IOSTAT=IOS ) I
              OUT ( 2 ) = IOS
              OUT ( 3 ) = I
              READ ( 14, '(I6,I6)', REC=3, IOSTAT=IOS ) I, J
              OUT ( 4 ) = IOS
              OUT ( 5 ) = I
              OUT ( 6 ) = J
              READ ( 14, '(A)', REC=1, IOSTAT=IOS ) WORD
              OUT ( 7 ) = IOS
              READ ( 14, '(I2,/,I2)', REC=N, IOSTAT=IOS ) I, J
              OUT ( 8 ) = IOS
              OUT ( 9 ) = I
              OUT ( 10 ) = J
              READ ( 14, '(I2)', REC=1, IOSTAT=IOS ) I
              OUT ( 11 ) = IOS
              READ ( 14, '(I2)', REC=40, IOSTAT=IOS ) I
              OUT ( 12 ) = IOS
              READ ( 14, '(I2)', REC=7, IOSTAT=IOS ) I
              OUT ( 13 ) = IOS
              OUT ( 14 ) = I
              WRITE ( 14, '(A)', REC=2, IOSTAT=IOS ) 'ABCDEFGHI'
              OUT ( 15 ) = IOS
              CLOSE ( 14, STATUS='DELETE', IOSTAT=IOS )
              OUT ( 16 ) = IOS
              END

              SUBROUTINE BORD ( NAME, OUT )
              CHARACTER*(*) NAME
              INTEGER OUT ( * ), IOS, I
              DOUBLE PRECISION D
              CHARACTER*3 C

              OPEN ( 15, FILE=NAME, FORM='UNFORMATTED', STATUS='NEW',
             .       CONVERT='BIG_ENDIAN', IOSTAT=IOS )
              OUT ( 1 ) = IOS
              WRITE ( 15 ) 42, 1.5D0, 'ABC'
              WRITE ( 15 ) 7
              BACKSPACE ( 15 )
              BACKSPACE ( 15 )
              READ ( 15, IOSTAT=IOS ) I, D, C
              OUT ( 2 ) = IOS
              OUT ( 3 ) = I
              OUT ( 4 ) = 0
              IF ( D .EQ. 1.5D0 .AND. C .EQ. 'ABC' ) OUT ( 4 ) = 1
              CLOSE ( 15 )

              OPEN ( 15, FILE=NAME, ACCESS='DIRECT', RECL=8, STATUS='OLD',
             .       CONVERT='LITTLE_ENDIAN' )
              READ ( 15, REC=1 ) OUT ( 5 ), OUT ( 6 )
              CLOSE ( 15, STATUS='DELETE' )
              END

              SUBROUTINE FAILS ( NAME )
              CHARACTER*(*) NAME
              OPEN ( UNIT=12, FILE=NAME, STATUS='OLD' )
              END
        """;
}
