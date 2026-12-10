using Dracocephalum.Fortrania.Tests.Emit;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// Common blocks in a project that is translated whole: two libraries of
/// the project share the block of a name, and units that take different
/// amounts of a named block are said.
/// </summary>
public sealed class TranslatorCommonBlockTests : IDisposable
{
    private const string Driver =
        """
        using Dracocephalum.Fortrania.Runtime;

        namespace Translated;

        public static unsafe class Driver
        {
            public static double[] Run()
            {
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                var core = context.GetOrCreate<Example.Toolkit.Core>();
                var extra = context.GetOrCreate<Example.Toolkit.Extra>();
                var given = 2.5;
                var r = new double[3];
                core.PUT(&given);
                fixed (double* address = r)
                {
                    extra.GET(address);
                }

                return r;
            }
        }
        """;

    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "common-" + Guid.NewGuid().ToString("N"));

    public TranslatorCommonBlockTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_WhenTwoLibrariesOfAProjectNameABlock_ShouldShareItAndSayThatTheyTakeDifferentAmountsOfIt()
    {
        // Arrange: neither library calls the other, and the second takes
        // more of the block than the first, which is made before it.
        Put("core/put.f", """
                  SUBROUTINE PUT ( V )
                  DOUBLE PRECISION V, HELD, LOCAL(2000)
                  COMMON /SHARED/ HELD
                  COMMON // COUNT
                  LOCAL(1) = V
                  HELD = LOCAL(1)
                  COUNT = COUNT + 1.0
                  END
            """);
        Put("extra/get.f", """
                  SUBROUTINE GET ( R )
                  DOUBLE PRECISION R(3), HELD, MORE
                  REAL COUNT, UNUSED(8)
                  COMMON /SHARED/ HELD, MORE
                  COMMON // COUNT, UNUSED
                  R(1) = HELD
                  R(2) = MORE
                  R(3) = COUNT
                  END
            """);
        var project = new TranslationProject
        {
            Name = "Example.Toolkit",
            Settings =
            [
                new TranslationOptions
                {
                    Folder = _root,
                    Output = "out",
                    Sources =
                    [
                        new TranslationOptions.SourceOptions { Name = "Core", Files = [new TranslationOptions.FileOptions { Paths = ["core/*.f"] }] },
                        new TranslationOptions.SourceOptions { Name = "Extra", Files = [new TranslationOptions.FileOptions { Paths = ["extra/*.f"] }] },
                    ],
                },
            ],
            Summary = Path.Combine(_root, "out", ProjectSummary.GetFileName("Example.Toolkit")),
        };

        // Act
        var result = Translator.Run(project, new TranslationRunOptions());

        // Assert: blank common is as large as each unit takes it, and
        // nothing is said of it.
        result.Succeeded.ShouldBeTrue(string.Join('\n', result.Messages));
        result.Messages.ShouldHaveSingleItem().Text.ShouldBe(
            "PUT takes 8 bytes of the common block SHARED, and GET takes 16; the block is given the larger size.");
        TranslatedProgram
            .FromSources(Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText).Append(Driver))
            .Run<double[]>("Run")
            .ShouldBe([2.5, 0.0, 1.0]);
    }

    [Fact]
    public void Run_WhenTwoBlockDataSubprogramsHaveValuesForOneBlock_ShouldRefuseTheSecond()
    {
        // Arrange
        Put("core/one.f", "      BLOCK DATA ONE|      INTEGER N|      COMMON /SHARED/ N|      DATA N / 1 /|      END|".Replace('|', (char)10));
        Put("core/two.f", "      BLOCK DATA TWO|      INTEGER N|      COMMON /SHARED/ N|      DATA N / 2 /|      END|".Replace('|', (char)10));
        var project = new TranslationProject
        {
            Name = "Example.Toolkit",
            Settings =
            [
                new TranslationOptions
                {
                    Folder = _root,
                    Output = "out",
                    Sources = [new TranslationOptions.SourceOptions { Name = "Core", Files = [new TranslationOptions.FileOptions { Paths = ["core/*.f"] }] }],
                },
            ],
            Summary = Path.Combine(_root, "out", ProjectSummary.GetFileName("Example.Toolkit")),
        };

        // Act
        var result = Translator.Run(project, new TranslationRunOptions());

        // Assert
        result.Succeeded.ShouldBeFalse();
        result.Messages.ShouldHaveSingleItem().Text.ShouldBe(
            "TWO gives the common block SHARED its first values, and ONE does too; a block has them from one block data subprogram.");
    }

    private void Put(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}
