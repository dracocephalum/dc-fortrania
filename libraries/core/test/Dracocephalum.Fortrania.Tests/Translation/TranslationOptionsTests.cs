using System.Runtime.InteropServices;
using System.Text.Json;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

public class TranslationOptionsTests
{
    [Fact]
    public void Parse_WhenTheTextIsASettingsFile_ShouldReadEverySource()
    {
        // Arrange
        const string Json =
            """
            {
              // Where the translation goes.
              "namespace": "Example.Tools",
              "output": "tools/tool",
              "sources": [
                { "name": "Core", "files": [ { "paths": [ "core/*.f" ] } ], "includes": [ "core/inc" ] },
                { "name": "Support", "class": "SupportLibrary", "files": [ { "paths": [ "support/*.f", "support/extra.for" ] } ] },
              ],
            }
            """;

        // Act
        var settings = TranslationOptions.Parse(Json);

        // Assert
        settings.Namespace.ShouldBe("Example.Tools");
        settings.Output.ShouldBe("tools/tool");
        settings.Sources.Select(source => source.Name).ShouldBe(["Core", "Support"]);
        settings.Sources[0].Includes.ShouldBe(["core/inc"]);
        settings.Sources[1].Class.ShouldBe("SupportLibrary");
        settings.Sources[1].Files.Single().Paths.ShouldBe(["support/*.f", "support/extra.for"]);
        settings.Folder.ShouldBeNull();
    }

    [Fact]
    public void Parse_WhenTheFileSaysHowTheCodeIsWritten_ShouldReadItFromItsGroupAndRefuseItAtTheRoot()
    {
        // Arrange
        const string Grouped =
            """
            {
              "output": ".",
              "emit": { "textConstantPooling": "disabled", "arrayLoopOptimization": "disabled", "argumentAliasing": "allowed" },
            }
            """;
        const string AtTheRoot =
            """
            { "output": ".", "arrayLoopOptimization": "disabled" }
            """;

        // Act
        var emit = TranslationOptions.Parse(Grouped).Emit;
        var unset = TranslationOptions.Parse("""{ "output": "." }""").Emit;

        // Assert
        (emit.TextConstantPooling, emit.ArrayLoopOptimization, emit.ArgumentAliasing).ShouldBe(
            (TranslationOptions.TextConstantPooling.Disabled, TranslationOptions.ArrayLoopOptimization.Disabled, TranslationOptions.ArgumentAliasing.Allowed));
        (unset.TextConstantPooling, unset.ArrayLoopOptimization, unset.ArgumentAliasing).ShouldBe(
            (TranslationOptions.TextConstantPooling.Enabled, TranslationOptions.ArrayLoopOptimization.Enabled, TranslationOptions.ArgumentAliasing.Forbidden));
        Should.Throw<JsonException>(() => TranslationOptions.Parse(AtTheRoot));
    }

    [Fact]
    public void Parse_WhenNothingButSourcesIsGiven_ShouldLeaveTheRestAsItIsByDefault()
    {
        // Act
        var settings = TranslationOptions.Parse("""{ "sources": [ { "name": "S", "files": [ { "paths": [ "a.f" ] } ] } ] }""");

        // Assert
        settings.Output.ShouldBeNull();
        settings.Sources[0].Includes.ShouldBeEmpty();
        settings.Sources[0].Files.Single().OSPlatform.ShouldBeNull();
        settings.Sources[0].Files.Single().ProcessArchitecture.ShouldBeNull();
    }

    [Fact]
    public void Parse_WhenFilesAreForAPlatform_ShouldReadThePlatformOfEach()
    {
        // Arrange
        const string Json =
            """
            {
              "sources": [
                {
                  "name": "Core",
                  "files": [
                    { "paths": [ "linux/*.f" ] },
                    { "paths": [ "windows/zzplatfm.f" ], "osPlatform": "windows" },
                    { "paths": [ "arm/*.f" ], "osPlatform": "macos", "processArchitecture": "arm64" },
                    { "paths": [ "x64/*.f" ], "processArchitecture": "X64" },
                  ],
                },
              ],
            }
            """;

        // Act
        var files = TranslationOptions.Parse(Json).Sources[0].Files;

        // Assert
        files.Select(entry => entry.OSPlatform).ShouldBe([null, "windows", "macos", null]);
        files.Select(entry => entry.ProcessArchitecture).ShouldBe([null, null, Architecture.Arm64, Architecture.X64]);
        files[1].Paths.ShouldBe(["windows/zzplatfm.f"]);
    }

    [Theory]
    [InlineData("""{ "sources": [], "colour": "red" }""")]
    [InlineData("""{ "output": ".", "sorces": [] }""")]
    [InlineData("""{ "name": "P", "sources": [] }""")]
    [InlineData("""{ "output": ".", "translate": false }""")]
    [InlineData("""{ "output": ".", "sources": [ { "name": "S", "files": "a.f" } ] }""")]
    [InlineData("""{ "output": ".", "sources": [ { "name": "S", "files": [ "a.f" ] } ] }""")]
    [InlineData("""{ "output": ".", "sources": [ { "name": "S", "files": [ { "paths": "a.f" } ] } ] }""")]
    [InlineData("""{ "projects": [ { "name": "P", "sources": [] } ] }""")]
    [InlineData("""{ "solution": "All.slnx" }""")]
    [InlineData("""{ "output": ".", "scaffold": "once" }""")]
    [InlineData("""{ "output": ".", "kind": "executable" }""")]
    [InlineData("""{ "output": ".", "entry": "MAIN" }""")]
    [InlineData("""{ "sources": [ { "name": "S", "files": [ { "paths": [ "a.f" ], "processArchitecture": "pdp11" } ] } ] }""")]
    [InlineData("""{ "sources": [ { "name": "S", "files": [ { "paths": [ "a.f" ], "form": "sideways" } ] } ] }""")]
    [InlineData("""{ "sources": [ { "name": "S", "files": [ { "paths": [ "a.f" ] } ], "definitions": { "FAST": "yes" } } ] }""")]
    [InlineData("""{ "sources": [ { "name": "S", "files": [ { "paths": [ "a.f" ] } ], "variants": [] } ] }""")]
    [InlineData("""{ "output": ".", "framework": "net10.0" }""")]
    [InlineData("""{ "output": ".", "runtime": { "package": "1.2.3" } }""")]
    [InlineData("""{ "output": ".", "references": [ "Q" ] }""")]
    [InlineData("""{ "output": ".", "properties": { "A": "B" } }""")]
    [InlineData("not json")]
    [InlineData("null")]
    public void Parse_WhenTheTextIsNotSettings_ShouldThrow(string json)
    {
        // Act & Assert
        Should.Throw<JsonException>(() => TranslationOptions.Parse(json));
    }

    [Fact]
    public void Load_WhenALocalSettingsFileIsBesideIt_ShouldReadItsVariables()
    {
        // Arrange
        var folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "example.fortrania.json");
        File.WriteAllText(path, """{ "variables": { "Sources": "shared" }, "sources": [] }""");
        File.WriteAllText(Path.Combine(folder, "example.fortrania.local.json"), """{ "variables": { "sources": "mine" } }""");

        try
        {
            // Act
            var settings = TranslationOptions.Load(path);

            // Assert
            settings.Variables["SOURCES"].Path.ShouldBe("shared");
            settings.LocalVariables["Sources"].ShouldBe("mine");
            TranslationOptions.GetLocalFile(path).ShouldBe(Path.Combine(folder, "example.fortrania.local.json"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Load_WhenGivenAFile_ShouldReadItAndTakeItsFolderAsTheSettings()
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, """{ "output": "there", "sources": [] }""");

        try
        {
            // Act
            var settings = TranslationOptions.Load(path);

            // Assert
            settings.Output.ShouldBe("there");
            settings.Folder.ShouldBe(Path.GetDirectoryName(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
