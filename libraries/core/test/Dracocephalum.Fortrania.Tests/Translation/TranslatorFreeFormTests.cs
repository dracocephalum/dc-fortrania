using Dracocephalum.Fortrania.Tests.Emit;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// Source in free form, as Fortran 90 has it: lines that go on by an
/// ampersand, inside a name and a character constant too, comments beside
/// statements and between their lines, several statements on a line, a
/// label, and a line far longer than the form once allowed. The expected
/// lines are what the reference compiler's program wrote.
/// </summary>
public sealed class TranslatorFreeFormTests : IDisposable
{
    private static readonly string Source = string.Join((char)10, [
        "! A subroutine in free form, with everything the form has.",
        "subroutine freef ( log )",
        "   character*(*) log          ! the file the lines go to",
        "   integer :: p, i, n; double precision :: v ( 40 ), total",
        "   character*24 text",
        "   logical first",
        string.Empty,
        "   p = 22",
        "   open ( p, file=log, status = 'new' )",
        "   n = 0 ; first = .true.",
        "   do i = 1, 40",
        "      v ( i ) = i * &",
        "         0.5d0",
        "   end do",
        "   ! A statement that goes on, with a comment between its lines.",
        "   total = v ( 1 ) + &   ! the first",
        "           ! and the rest",
        "           v ( 2 ) + v ( 3 )",
        "   write ( p, '(a,f8.2)' ) 'three ', total",
        "   text = 'cut in &",
        "          &two; not a comment ! here'",
        "   write ( p, '(3a)' ) '[', text, ']'",
        "   text = \"an \"\"ampersand\"\" & stays\"",
        "   write ( p, '(3a)' ) '[', text, ']'",
        "   tot&",
        "   &al = " + string.Join(" + ", Enumerable.Range(1, 40).Select(index => $"v({index})")),
        "   write ( p, '(a,f10.2)' ) 'forty ', total",
        "   if ( total > 400.0d0 .and. n == 0 ) then",
        "      n = n + 1",
        "   else if ( total <= 0.0d0 ) then",
        "      n = -1",
        "   end if",
        "   go to 20",
        "   n = 99",
        "20 continue ; write ( p, '(a,i4)' ) 'label ', n",
        "   do i = 1, 3 ; n = n + i ; end do",
        "   if ( n /= 7 ) n = 0",
        "   write ( p, '(a,i4,l2)' ) 'loops ', n, first",
        "   close ( p )",
        "end subroutine freef",
        string.Empty,
    ]);

    private static readonly string[] Expected =
    [
        "three     3.00",
        "[cut in two; not a commen]",
        "[an \"ampersand\" & stays  ]",
        "forty     410.00",
        "label    1",
        "loops    7 T",
    ];

    private const string Driver =
        """
        using Dracocephalum.Fortrania.Runtime;

        namespace Translated;

        public static unsafe class Driver
        {
            public static string Run()
            {
                var path = System.IO.Path.Combine(System.AppContext.BaseDirectory, System.Guid.NewGuid().ToString("N") + ".txt");
                var log = System.Text.Encoding.UTF8.GetBytes(path);
                using (var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, new FortranIO(new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) }, FortranHeap.Native, [new DiskFileProvider()])))
                {
                    fixed (byte* report = log)
                    {
                        context.GetOrCreate<Example.Toolkit.Core>().FREEF(report, log.Length);
                    }
                }

                var text = System.IO.File.ReadAllText(path);
                System.IO.File.Delete(path);
                return text;
            }
        }
        """;

    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "free-" + Guid.NewGuid().ToString("N"));

    public TranslatorFreeFormTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("free.f90", null)]
    [InlineData("free.F95", null)]
    [InlineData("free.f", SourceForm.Free)]
    public void Run_WhenAFileIsInFreeFormByItsNameOrByItsSetting_ShouldWriteWhatTheReferenceCompilersProgramWrites(string file, SourceForm? form)
    {
        // Arrange
        var result = Translate(file, form);
        result.Messages.Where(message => message.IsError).ShouldBeEmpty();
        var program = TranslatedProgram.FromSources(
            Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText).Append(Driver));

        // Act
        var lines = program.Run<string>("Run").ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.ShouldBe(Expected);
    }

    [Fact]
    public void Run_WhenAFileOfFreeFormIsReadAsFixedForm_ShouldRefuseIt()
    {
        // Act
        var result = Translate("free.f90", SourceForm.Fixed);

        // Assert
        result.Messages.Where(message => message.IsError).ShouldNotBeEmpty();
    }

    private TranslationResult Translate(string file, SourceForm? form)
    {
        Directory.CreateDirectory(Path.Combine(_root, "core"));
        File.WriteAllText(Path.Combine(_root, "core", file), Source);
        return Translator.Run(
            [
                new TranslationProject
                {
                    Name = "Example.Toolkit",
                    Settings =
                    [
                        new TranslationOptions
                        {
                            Folder = _root,
                            Output = "out/Example.Toolkit",
                            Sources = [new TranslationOptions.SourceOptions { Name = "Core", Files = [new TranslationOptions.FileOptions { Paths = ["core/" + file], Form = form }] }],
                        },
                    ],
                    Summary = Path.Combine(_root, "out", "Example.Toolkit", ProjectSummary.GetFileName("Example.Toolkit")),
                },
            ],
            new TranslationRunOptions());
    }
}
