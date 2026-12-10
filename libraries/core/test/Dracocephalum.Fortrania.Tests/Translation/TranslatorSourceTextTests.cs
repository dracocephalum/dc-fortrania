using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>
/// What a translation says of the files it is given as they are: a name
/// two files define, and a carriage return that ends no line.
/// </summary>
public sealed class TranslatorSourceTextTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "text-" + Guid.NewGuid().ToString("N"));

    public TranslatorSourceTextTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_WhenTwoFilesDefineProceduresOfOneName_ShouldSayEachWithBothFiles()
    {
        // Arrange: a library that comes as two sets of files, each with
        // the helpers of the other.
        Put("core/a.f", "      SUBROUTINE ONE\n      END\n      SUBROUTINE HELP\n      END\n      SUBROUTINE MORE\n      ENTRY ALSO\n      END\n");
        Put("core/b.f", "      SUBROUTINE TWO\n      END\n      SUBROUTINE HELP\n      END\n      SUBROUTINE ALSO\n      END\n");

        // Act
        var result = Translate();

        // Assert: each is said, and not the first alone.
        var first = Path.GetFullPath(Path.Combine(_root, "core/a.f"));
        result.Succeeded.ShouldBeFalse();
        result.Messages.Select(message => $"{Path.GetFileName(message.File)} {message.Line}: {message.Text}").ShouldBe(
        [
            $"b.f 3: HELP is defined here and in {first}, line 3; a library has one procedure of a name.",
            $"b.f 5: ALSO is defined here and in {first}, line 6; a library has one procedure of a name.",
        ]);
    }

    [Fact]
    public void Run_WhenALineHasACarriageReturnThatEndsNoLine_ShouldTranslateWithoutItAndSaySo()
    {
        // Arrange: one in a comment, as a library has it, and one in a statement.
        Put("core/a.f", "      SUBROUTINE ONE ( N )\nC     A COMMENT\rTHAT GOES ON\n      INTEGER N\n      N = 1\r2\n      END\n");

        // Act
        var result = Translate();

        // Assert
        result.Succeeded.ShouldBeTrue();
        var message = result.Messages.ShouldHaveSingleItem();
        message.IsError.ShouldBeFalse();
        message.Line.ShouldBe(2);
        message.Text.ShouldBe("A carriage return that ends no line was taken out, 2 in all: the lines of the file end otherwise.");
        File.ReadAllText(Path.Combine(_root, "out/Example/Generated/Core/ONE.g.cs")).ShouldContain("= 12;");
    }

    [Fact]
    public void Run_WhenAStatementGoesOnPastColumn72_ShouldSaySoAndNotOfTheNumberOfACard()
    {
        // Arrange: the second line is typed too long, and the third has
        // the number of its card.
        Put("core/a.f", "      SUBROUTINE ONE ( N )\n      INTEGER N, FIRST, SECOND, THIRD, FOURTH, FIFTH, SIXTH, SEVENTH, EIGHTH\n      N = 12" + new string(' ', 60) + "00010001\n      END\n");

        // Act
        var result = Translate();

        // Assert
        result.Succeeded.ShouldBeTrue();
        var message = result.Messages.ShouldHaveSingleItem();
        message.IsError.ShouldBeFalse();
        message.Line.ShouldBe(2);
        message.Text.ShouldBe("A statement goes on past column 72, where nothing is read, in 1 lines of the file.");
    }

    [Fact]
    public void Run_WhenTheLinesOfAFileEndWithCarriageReturnsAlone_ShouldReadEachAsALine()
    {
        // Arrange
        Put("core/a.f", "      SUBROUTINE ONE ( N )\r      INTEGER N\r      N = 12\r      END\r");

        // Act
        var result = Translate();

        // Assert
        result.Succeeded.ShouldBeTrue();
        result.Messages.ShouldBeEmpty();
        File.ReadAllText(Path.Combine(_root, "out/Example/Generated/Core/ONE.g.cs")).ShouldContain("= 12;");
    }

    private TranslationResult Translate() => Translator.Run(
        [
            new TranslationProject
            {
                Name = "Example",
                Settings =
                [
                    new TranslationOptions
                    {
                        Folder = _root,
                        Output = "out/Example",
                        Sources = [new TranslationOptions.SourceOptions { Name = "Core", Files = [new TranslationOptions.FileOptions { Paths = ["core/*.f"] }] }],
                    },
                ],
                Summary = Path.Combine(_root, "out", "Example", ProjectSummary.GetFileName("Example")),
            },
        ],
        new TranslationRunOptions());

    private void Put(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}
