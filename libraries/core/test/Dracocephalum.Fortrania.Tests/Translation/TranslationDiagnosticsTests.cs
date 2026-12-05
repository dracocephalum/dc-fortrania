using System.Text.Json;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

/// <summary>What a run reported, as the file of it holds it.</summary>
public class TranslationDiagnosticsTests
{
    private static readonly string Source = Path.GetFullPath("sources/core/both.f");

    [Fact]
    public void Write_WhenTheRunHadErrorsAndWarnings_ShouldGiveEachItsLevelItsTextAndWhereItIs()
    {
        // Arrange
        var result = new TranslationResult(
            [
                new TranslationMessage(true, Source, 12, "A constant never ends."),
                new TranslationMessage(false, Source, 0, "The file has no program unit."),
                new TranslationMessage(true, null, 0, "The settings name no sources."),
            ],
            [],
            [],
            0);

        // Act
        using var report = Read(result);
        var results = report.RootElement.GetProperty("runs")[0].GetProperty("results");

        // Assert
        (report.RootElement.GetProperty("version").GetString(), report.RootElement.GetProperty("runs").GetArrayLength()).ShouldBe(("2.1.0", 1));
        report.RootElement.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver").GetProperty("name").GetString().ShouldBe("Fortrania");
        results.EnumerateArray().Select(Describe).ShouldBe(
            [
                $" error {new Uri(Source).AbsoluteUri} 12 A constant never ends.",
                $" warning {new Uri(Source).AbsoluteUri} 0 The file has no program unit.",
                " error  0 The settings name no sources.",
            ]);
    }

    [Fact]
    public void Write_WhenTheRunFoundWhatIsNoWarning_ShouldGiveEachAsANoteOfItsRule()
    {
        // Arrange
        var result = new TranslationResult([], [], [], 3)
        {
            AliasedPlaces = [new AliasedPlace("Example", "Core", "BOTH", Source, "V", "ADDTO", 1, 2, 7)],
            UnalignedPlaces = [new UnalignedPlace("Example", "Core", "BOTH", Source, "D", 4, 8, 3)],
            WidenedPlaces = [new WidenedPlace("Example", "Core", "BOTH", Source, "R", "TAKES", 2, 9)],
        };

        // Act
        using var report = Read(result);
        var run = report.RootElement.GetProperty("runs")[0];

        // Assert
        run.GetProperty("results").EnumerateArray().Select(Describe).ShouldBe(
            [
                $"aliased-arguments note {new Uri(Source).AbsoluteUri} 7 BOTH passes V as arguments 1 and 2 of ADDTO, which may give one of them a value. FORTRAN 77 forbids it; the two arguments of ADDTO are left behind their addresses.",
                $"unaligned-variable note {new Uri(Source).AbsoluteUri} 3 D of BOTH begins at byte 4 of the storage it shares, which is no multiple of 8, its type's alignment.",
                $"widened-argument note {new Uri(Source).AbsoluteUri} 9 BOTH passes R, of a 4-byte type, as argument 2 of TAKES, which takes a DOUBLE PRECISION; it may then be read off a multiple of 8.",
            ]);
        run.GetProperty("tool").GetProperty("driver").GetProperty("rules").EnumerateArray().Select(rule => rule.GetProperty("id").GetString()).ShouldBe(
            [TranslationDiagnostics.AliasedArgumentsRule, TranslationDiagnostics.UnalignedVariableRule, TranslationDiagnostics.WidenedArgumentRule]);
    }

    [Fact]
    public void Write_WhenACallThatPassesOneStorageTwiceIsWarnedOf_ShouldSayItOnce()
    {
        // Arrange: the call is among what the run found and has a
        // warning of its own, at the same line.
        var result = new TranslationResult([new TranslationMessage(false, Source, 7, "BOTH passes V as arguments 1 and 2 of ADDTO.")], [], [], 1)
        {
            AliasedPlaces = [new AliasedPlace("Example", "Core", "BOTH", Source, "V", "ADDTO", 1, 2, 7)],
        };

        // Act
        using var report = Read(result);

        // Assert
        report.RootElement.GetProperty("runs")[0].GetProperty("results").EnumerateArray().Select(Describe).ShouldBe(
            [$" warning {new Uri(Source).AbsoluteUri} 7 BOTH passes V as arguments 1 and 2 of ADDTO."]);
    }

    [Fact]
    public void ReadMessages_WhenAFileOfDiagnosticsIsRead_ShouldGiveItsErrorsAndWarningsAsTheyWereAndNoNote()
    {
        // Arrange
        TranslationMessage[] messages =
        [
            new(true, Source, 12, "A constant never ends."),
            new(false, Source, 0, "The file has no program unit."),
            new(true, null, 0, "The settings name no sources."),
        ];
        var result = new TranslationResult(messages, [], [], 0)
        {
            UnalignedPlaces = [new UnalignedPlace("Example", "Core", "BOTH", Source, "D", 4, 8, 3)],
        };
        var path = Path.Combine(AppContext.BaseDirectory, "diagnostics-" + Guid.NewGuid().ToString("N"), "run.sarif");

        // Act
        IReadOnlyList<TranslationMessage> read;
        try
        {
            TranslationDiagnostics.Write(result, path);
            read = TranslationDiagnostics.ReadMessages(path);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }

        // Assert
        read.ShouldBe(messages);
    }

    private static JsonDocument Read(TranslationResult result)
    {
        using var stream = new MemoryStream();
        TranslationDiagnostics.Write(result, stream);
        return JsonDocument.Parse(stream.ToArray());
    }

    // A result on a line: its rule, its level, its file, its line and
    // its text, with nothing where it has none.
    private static string Describe(JsonElement result)
    {
        var rule = result.TryGetProperty("ruleId", out var id) ? id.GetString() : string.Empty;
        var file = string.Empty;
        var line = 0;
        if (result.TryGetProperty("locations", out var locations))
        {
            var place = locations[0].GetProperty("physicalLocation");
            file = place.GetProperty("artifactLocation").GetProperty("uri").GetString();
            line = place.TryGetProperty("region", out var region) ? region.GetProperty("startLine").GetInt32() : 0;
        }

        return $"{rule} {result.GetProperty("level").GetString()} {file} {line} {result.GetProperty("message").GetProperty("text").GetString()}";
    }
}
