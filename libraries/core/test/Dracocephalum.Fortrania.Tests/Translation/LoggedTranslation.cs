using Dracocephalum.Fortrania.Tests.Emit;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// One file of source translated as a translation of files is, by its
/// name and its settings, and run: a subroutine of it that takes the name
/// of a file and writes its lines there. It is what a test of how a file
/// is read stands on, where the tests of what is written translate text
/// they hold.
/// </summary>
internal sealed class LoggedTranslation : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "logged-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _files = [];

    public LoggedTranslation() => Directory.CreateDirectory(Path.Combine(_root, "core"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Gets the names the conditions of the C preprocessor are asked about, each with its number; none unless added.</summary>
    public Dictionary<string, long> Definitions { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the folder what is translated is written under.</summary>
    public string Output => Path.Combine(_root, "out");

    /// <summary>Adds a file to those translated with the one <see cref="Translate"/> is given.</summary>
    public void Add(string file, string source)
    {
        File.WriteAllText(Path.Combine(_root, "core", file), source);
        _files.Add(file);
    }

    /// <summary>Translates a file of the name given, in the form given or the form its name says, with those added before.</summary>
    public TranslationResult Translate(string file, string source, SourceForm? form = null)
    {
        Add(file, source);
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
                            Sources =
                            [
                                new TranslationOptions.SourceOptions
                                {
                                    Name = "Core",
                                    Files = [new TranslationOptions.FileOptions { Paths = [.. _files.Select(name => "core/" + name)], Form = form }],
                                    Definitions = Definitions,
                                },
                            ],
                        },
                    ],
                    Summary = Path.Combine(_root, "out", "Example.Toolkit", ProjectSummary.GetFileName("Example.Toolkit")),
                },
            ],
            new TranslationRunOptions());
    }

    /// <summary>Translates a file, which is to be without error, and gives the lines its subroutine of the name given writes.</summary>
    public string[] Run(string file, string source, string routine, SourceForm? form = null)
    {
        Translate(file, source, form).Messages.Where(message => message.IsError).ShouldBeEmpty();
        var driver =
            $$"""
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
                            context.GetOrCreate<Example.Toolkit.Core>().{{routine}}(report, log.Length);
                        }
                    }

                    var text = System.IO.File.ReadAllText(path);
                    System.IO.File.Delete(path);
                    return text;
                }
            }
            """;
        var program = TranslatedProgram.FromSources(
            Directory.GetFiles(Path.Combine(_root, "out"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText).Append(driver));
        return program.Run<string>("Run").ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
