using Dracocephalum.Fortrania.Tests.Emit;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// Local arrays of complex values in a project that is translated whole,
/// where the arrays of a unit are laid out in one run of bytes.
/// </summary>
public sealed class TranslatorComplexLocalArrayTests : IDisposable
{
    // A driver for a library Core of the project Example.Toolkit: each test
    // gives the statements of its Run.
    private const string DriverShell =
        """
        using Dracocephalum.Fortrania.Runtime;

        namespace Translated;

        public static unsafe class Driver
        {
            public static double[] Run()
            {
                using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()]));
                var core = context.GetOrCreate<Example.Toolkit.Core>();
                BODY
            }
        }
        """;

    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "complex-" + Guid.NewGuid().ToString("N"));

    public TranslatorComplexLocalArrayTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_WhenAUnitHasLocalArraysOfComplexValues_ShouldGiveEachItsOwnStorage()
    {
        // Arrange: an element of double precision takes sixteen bytes, and
        // an array laid out as if it took eight lies over the next one.
        Put("core/locals.f", """
                  SUBROUTINE LOCALS ( R )
                  DOUBLE PRECISION R(8)
                  COMPLEX*16 A(4), B(4), ZS, ZT
                  COMPLEX C(4), D(4), CS, CT
                  INTEGER I
                  DO 10 I = 1, 4
                     A(I) = DCMPLX ( I, -I )
                     C(I) = CMPLX ( I, -I )
               10 CONTINUE
                  DO 20 I = 1, 4
                     B(I) = DCMPLX ( 10 * I, 100 * I )
                     D(I) = CMPLX ( 10 * I, 100 * I )
               20 CONTINUE
                  ZS = A(1) + A(2) + A(3) + A(4)
                  ZT = B(1) + B(2) + B(3) + B(4)
                  CS = C(1) + C(2) + C(3) + C(4)
                  CT = D(1) + D(2) + D(3) + D(4)
                  R(1) = DBLE ( ZS )
                  R(2) = DIMAG ( ZS )
                  R(3) = DBLE ( ZT )
                  R(4) = DIMAG ( ZT )
                  R(5) = REAL ( CS )
                  R(6) = AIMAG ( CS )
                  R(7) = REAL ( CT )
                  R(8) = AIMAG ( CT )
                  END
            """);
        const string Body =
            """
            var r = new double[8];
            fixed (double* address = r)
            {
                core.LOCALS(address);
            }

            return r;
            """;

        // Act
        var result = Translate();

        // Assert
        result.Succeeded.ShouldBeTrue(string.Join('\n', result.Messages));
        Text("LOCALS.g.cs").ShouldContain("FortranDoubleComplex* b = (FortranDoubleComplex*)(_locals + 64);");
        Run(Body).ShouldBe([10.0, -10.0, 100.0, 1000.0, 10.0, -10.0, 100.0, 1000.0]);
    }

    private TranslationProject Project(string name, string output, string source, string files) => new()
    {
        Name = name,
        Settings =
        [
            new TranslationOptions
            {
                Folder = _root,
                Output = output,
                Sources = [new TranslationOptions.SourceOptions { Name = source, Files = [new TranslationOptions.FileOptions { Paths = [files] }] }],
            },
        ],
        Summary = Path.Combine(_root, output, ProjectSummary.GetFileName(name)),
    };

    private TranslationResult Translate() =>
        Translator.Run(Project("Example.Toolkit", "out", "Core", "core/*.f"), new TranslationRunOptions());

    private double[] Run(string body) => TranslatedProgram
        .FromSources(Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .Append(DriverShell.Replace("BODY", body, StringComparison.Ordinal)))
        .Run<double[]>("Run");

    private void Put(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    // A file of the library's translation.
    private string Text(string name) =>
        File.ReadAllText(Path.Combine(_root, "out", Translator.GeneratedFolder, "Core", name)).ReplaceLineEndings("\n");
}
