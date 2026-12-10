using Dracocephalum.Fortrania.Emit;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Emit;

/// <summary>
/// Runs the translated sample of files and unformatted records. Every
/// expected value is what the reference compiler's program printed for the
/// same source.
/// </summary>
public class CSharpEmitterInputOutputTests
{
    private const string Driver =
        """
            private static string NewName() =>
                System.IO.Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".bin");

            public static object[] Records()
            {
                using var library = new Standalone();
                var name = System.Text.Encoding.UTF8.GetBytes(NewName());
                var results = new int[24];
                byte* word = stackalloc byte[8];
                double* values = stackalloc double[2];
                fixed (byte* file = name)
                fixed (int* first = results)
                {
                    library.RECS(file, name.Length, first, word, 8, values);
                }

                return [results, System.Text.Encoding.ASCII.GetString(word, 8), values[0], values[1]];
            }

            public static int[] Sequence()
            {
                using var library = new Standalone();
                var name = System.Text.Encoding.UTF8.GetBytes(NewName());
                var results = new int[16];
                fixed (byte* file = name)
                fixed (int* first = results)
                {
                    library.SEQS(file, name.Length, first);
                }

                return results;
            }

            public static object[] TextByNumber()
            {
                using var library = new Standalone();
                var name = System.Text.Encoding.UTF8.GetBytes(NewName());
                var results = new int[16];
                byte* word = stackalloc byte[12];
                fixed (byte* file = name)
                fixed (int* first = results)
                {
                    library.FDIR(file, name.Length, first, word, 12);
                }

                return [results, System.Text.Encoding.ASCII.GetString(word, 12)];
            }

            public static int[] OtherOrder()
            {
                using var library = new Standalone();
                var name = System.Text.Encoding.UTF8.GetBytes(NewName());
                var results = new int[6];
                fixed (byte* file = name)
                fixed (int* first = results)
                {
                    library.BORD(file, name.Length, first);
                }

                return results;
            }

            public static int Fails()
            {
                using var library = new Standalone();
                var name = System.Text.Encoding.UTF8.GetBytes(NewName());
                fixed (byte* file = name)
                {
                    try
                    {
                        library.FAILS(file, name.Length);
                        return 0;
                    }
                    catch (FortranIOException exception)
                    {
                        return exception.Status;
                    }
                }
            }
        """;

    private static readonly Lazy<TranslatedProgram> Program = new(() => TranslatedProgram.Compile(RecordSample.Source, Driver));

    [Fact]
    public void Run_WhenRecordsAreWrittenAndReadByNumber_ShouldTransferEveryItemAndGiveEachStatementItsStatus()
    {
        // Act
        var results = Program.Value.Run<object[]>("Records");

        // Assert
        results[0].ShouldBe(new[] { 0, -1, 0, 0, 8, 0, 10, 9, 8, 7, 0, 0, 5002, 5016, 5015, 111, 11, 11, 11, 0, 0, 2, -1, 0 });
        results[1].ShouldBe("ABCDEFGH");
        results[2].ShouldBe(1.5);
        results[3].ShouldBe(-0.75);
    }

    [Fact]
    public void Run_WhenRecordsAreWrittenAndReadInSequence_ShouldGiveEachStatementTheReferenceCompilersStatus()
    {
        // Act
        var results = Program.Value.Run<int[]>("Sequence");

        // Assert
        results.ShouldBe([0, 0, 42, 1, 5016, 5016, 7, -1, 5008, 0, 0, 7, -1, 0, 99, -1]);
    }

    [Fact]
    public void Emit_WhenAStatementTransfersTheNextRecord_ShouldBeginItWithNoRecordNumber()
    {
        // Act
        var file = TranslatedProgram.Translate(RecordSample.Source)[1];

        // Assert
        file.ShouldContain("_io.WriteUnformatted(ProgramUnits.SEQS.Value, 13);", Case.Sensitive);
        file.ShouldContain(
            """
                    _io.ReadUnformatted(ProgramUnits.SEQS.Value, 13);
                    _io.Require(_io.EndRead());
            """.ReplaceLineEndings("\n"),
            Case.Sensitive);
    }

    [Fact]
    public void Run_WhenTextIsWrittenAndReadByRecordNumber_ShouldGiveEachStatementTheReferenceCompilersStatus()
    {
        // Act
        var results = Program.Value.Run<object[]>("TextByNumber");

        // Assert
        results[0].ShouldBe(new[] { 0, 0, 42, 0, 42, 0, 0, 0, 11, 22, 5010, 5002, 0, 0, -2, 0 });
        results[1].ShouldBe("ABCDEFGH    ");
    }

    [Fact]
    public void Emit_WhenAStatementTransfersTextByRecordNumber_ShouldGiveTheRecordByNameAfterTheFormat()
    {
        // Act
        var file = TranslatedProgram.Translate(RecordSample.Source)[2];

        // Assert
        file.ShouldContain("_io.WriteFormatted(ProgramUnits.FDIR.Value, 14, \"(I2,/,I2)\"u8, record: n);", Case.Sensitive);
        file.ShouldContain("_io.WriteFormatted(ProgramUnits.FDIR.Value, 14, \"()\"u8, record: n + 2);", Case.Sensitive);
        file.ShouldContain("_io.ReadFormatted(ProgramUnits.FDIR.Value, 14, \"(I3)\"u8, record: 3);", Case.Sensitive);
    }

    [Fact]
    public void Run_WhenAFileIsOpenedInTheOtherByteOrder_ShouldReadBackWhatItWroteAndHoldItTurnedRound()
    {
        // Act
        var results = Program.Value.Run<int[]>("OtherOrder");

        // Assert: the last two are the first count and the first number
        // as the file holds them, read in the order of the machines the
        // tests run on.
        results.ShouldBe([0, 0, 42, 1, 251658240, 704643072]);
    }

    [Fact]
    public void Emit_WhenAnOpenSaysAByteOrder_ShouldPassItByName()
    {
        // Act
        var file = TranslatedProgram.Translate(RecordSample.Source)[3];

        // Assert
        file.ShouldContain("form: \"UNFORMATTED\"u8, convert: \"BIG_ENDIAN\"u8);", Case.Sensitive);
        file.ShouldContain("recl: 8, convert: \"LITTLE_ENDIAN\"u8));", Case.Sensitive);
    }

    [Fact]
    public void Run_WhenAStatementWithoutIostatFails_ShouldThrowWithTheStatusItWouldHaveGiven() =>
        Program.Value.Run<int>("Fails").ShouldBe(2);

    [Fact]
    public void Emit_WhenAStatementTransfersRecords_ShouldBeginItPassEachItemAndEndIt()
    {
        // Act
        var file = TranslatedProgram.Translate(RecordSample.Source)[0];

        // Assert
        file.ShouldContain(
            """
                    _io.WriteUnformatted(ProgramUnits.RECS.Value, unit, record: 4);
                    for (i = 4; i >= 1; i -= 1)
                    {
                        _io.Put(&ia[i - 1], 4, 4);
                    }
                    _io.Put(Arg(&_d1, d[0] + d[1]), 8, 8);
                    _io.Require(_io.EndWrite());

                    _io.ReadUnformatted(ProgramUnits.RECS.Value, unit, record: 2);
                    _io.Get(word, 8, 1);
                    _io.Get(vals, 16, 8);
                    _io.Get(&@out[4], 4, 4);
                    ios = _io.EndRead();
            """.ReplaceLineEndings("\n"),
            Case.Sensitive);
    }

    [Fact]
    public void Emit_WhenAStatementConnectsOrInquires_ShouldPassEachSpecifierByName()
    {
        // Act
        var file = TranslatedProgram.Translate(RecordSample.Source)[0];

        // Assert
        file.ShouldContain("ios = _io.Open(ProgramUnits.RECS.Value, unit, file: new(name, name_len), status: \"NEW\"u8, access: \"DIRECT\"u8, recl: reclen);");
        file.ShouldContain("ios = _io.Close(ProgramUnits.RECS.Value, unit, status: \"DELETE\"u8);");
        file.ShouldContain("_io.Require(_io.InquireUnit(ProgramUnits.RECS.Value, unit, opened: &op, number: &n, named: &nmd, name: found, nameLength: 255));");
        file.ShouldContain("ios = _io.InquireFile(ProgramUnits.RECS.Value, new(name, name_len), exist: &ex, opened: &op, number: &n);");
        file.ShouldContain("ios = _io.Rewind(ProgramUnits.RECS.Value, unit);");
    }

    [Fact]
    public void Emit_WhenAUnitIsWritten_ShouldWriteItsClassNestedWithTheOthers()
    {
        // Act
        var file = TranslatedProgram.Translate(RecordSample.Source)[0];

        // Assert
        file.ShouldContain("    public static partial class ProgramUnits");
        file.ShouldContain("        /// <summary>The program unit RECS.</summary>");
        file.ShouldContain("        public sealed class RECS : FortranProgramUnit { public static readonly RECS Value = new(); private RECS() { } }");
    }

    [Fact]
    public void ProgramUnitsClass_ShouldBeTheNameTheRuntimeLooksFor()
    {
        UnitEmitter.ProgramUnitsClass.ShouldBe(Dracocephalum.Fortrania.Runtime.FortranProgramUnit.ContainerName);
        UnitEmitter.ProgramUnitInstance.ShouldBe(Dracocephalum.Fortrania.Runtime.FortranProgramUnit.InstanceName);
    }

    [Fact]
    public void Emit_WhenAStatementOfAnEntryNamesAUnit_ShouldSayTheProgramUnitTheEntryIsOf()
    {
        // Arrange
        const string Source =
            """
                  SUBROUTINE TOP ( N )
                  INTEGER N
                  N = 1
                  RETURN
                  ENTRY SIDE ( N )
                  REWIND ( N )
                  END
                  SUBROUTINE OTHER ( N )
                  INTEGER N
                  REWIND ( N )
                  END
            """;
        const string Origins =
            """
                public static string[] Origins()
                {
                    using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                    var library = new Library(context);
                    var unit = 11;
                    library.SIDE(&unit);
                    var first = context.IO.CurrentProgramUnit!;
                    library.OTHER(&unit);
                    var second = context.IO.CurrentProgramUnit!;
                    return [first.ToString(), second.ToString(), first.Library.Type.Name, (first.Library == second.Library).ToString()];
                }
            """;

        // Act
        var origins = TranslatedProgram.Compile(Source, Origins).Run<string[]>("Origins");

        // Assert
        origins.ShouldBe(["Library.TOP", "Library.OTHER", "Library", "True"]);
    }

    [Fact]
    public void Emit_WhenAStatementTransfersToACharacterVariable_ShouldNotSayWhichProgramUnitItIsIn()
    {
        // Arrange
        const string Source =
            """
                  SUBROUTINE SHOW ( N, LINE )
                  INTEGER N
                  CHARACTER*(*) LINE
                  WRITE ( LINE, '(I4)' ) N
                  END
            """;

        // Act
        var file = TranslatedProgram.Translate(Source)[0];

        // Assert
        file.ShouldContain("_io.WriteFormatted(line, line_len, 1, \"(I4)\"u8);");
        file.ShouldNotContain("ProgramUnits.SHOW.Value");
    }

    [Fact]
    public void Emit_WhenAWholeArrayOfAdjustableSizeIsTransferred_ShouldWorkOutItsBytesWhenTheProgramRuns()
    {
        // Arrange
        const string Source =
            """
                  SUBROUTINE DUMP ( UNIT, N, M, TABLE, NAMES )
                  INTEGER UNIT, N, M
                  DOUBLE PRECISION TABLE ( 2, 0:N )
                  CHARACTER*(*) NAMES ( M )
                  WRITE ( UNIT, REC=1 ) TABLE, NAMES
                  END
            """;

        // Act
        var file = TranslatedProgram.Translate(Source)[0];

        // Assert
        file.ShouldContain("_io.Put(table, 16 * (*n - 0 + 1), 8);");
        file.ShouldContain("_io.Put(names, names_len * *m, 1);");
    }

    [Theory]
    [InlineData("      SUBROUTINE S ( X )|      ENDFILE ( 9, IOMSG=X )|      END", "Line 2: ENDFILE with IOMSG cannot be translated yet.")]
    [InlineData("      SUBROUTINE S ( X )|      OPEN ( 9, POSITION='APPEND' )|      END", "Line 2: OPEN with POSITION cannot be translated yet.")]
    [InlineData("      SUBROUTINE S ( X )|      INTEGER N|      INQUIRE ( 9, PAD=N )|      END", "Line 3: INQUIRE with PAD cannot be translated yet.")]
    [InlineData("      SUBROUTINE S ( X, T )|      DOUBLE PRECISION T ( * )|      WRITE ( 9, REC=1 ) T|      END", "Line 3: an array of assumed size in an input or output list cannot be translated yet.")]
    public void Emit_WhenAStatementIsOfAKindNotTranslatedYet_ShouldSayWhatAndWhere(string source, string message)
    {
        // Act & Assert
        Should.Throw<FortranUnsupportedConstructException>(() => TranslatedProgram.Translate(source.Replace('|', '\n')))
            .Message.ShouldBe(message);
    }
}
