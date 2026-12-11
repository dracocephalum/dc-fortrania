using System.Formats.Tar;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Shouldly;

namespace Dracocephalum.Fortrania.Conformance.Tests;

public sealed class SuiteVerifierTests : IDisposable
{
    private const string Doubled = "      PROGRAM FM200\n\n      PROGRAM FM200                                                     00010200\n      END\n";
    private const string Single = "      PROGRAM FM001\n\nC     A COMMENT\n      END\n";

    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "verify-" + Guid.NewGuid().ToString("N"));

    public SuiteVerifierTests() => Directory.CreateDirectory(Path.Combine(_root, "suite"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_WhenTheSuiteKeptIsTheArchiveWithItsDoubledFirstLinesTakenOff_ShouldSaySo()
    {
        // Arrange
        var archive = MakeArchive(("FM001.FOR", Single), ("FM200.FOR", Doubled), ("FM200.DAT", "1 2 3\n"));
        Describe(archive);
        Keep("FM001.FOR", Single);
        Keep("FM200.FOR", "      PROGRAM FM200                                                     00010200\n      END\n");
        Keep("FM200.DAT", "1 2 3\n");
        Keep("README.md", "# A suite\n");

        // Act
        var (status, said, wrong) = Verify(archive);

        // Assert
        wrong.ShouldBeEmpty();
        said.ShouldBe("The suite kept is the archive at https://example.org/suite.tar: 3 files, 1 of them with a doubled first line taken off and nothing else altered.\n");
        status.ShouldBe(ConformanceCommand.Agreed);
    }

    [Fact]
    public void Run_WhenAFileKeptIsNotWhatTheArchiveHas_ShouldNameEachThatDiffers()
    {
        // Arrange: one altered otherwise, one left doubled, one not kept,
        // and one kept that the archive has not.
        var archive = MakeArchive(("FM001.FOR", Single), ("FM200.FOR", Doubled), ("FM200.DAT", "1 2 3\n"));
        Describe(archive);
        Keep("FM001.FOR", Single.Replace("A COMMENT", "ANOTHER", StringComparison.Ordinal));
        Keep("FM200.FOR", Doubled);
        Keep("EXTRA.FOR", Single);

        // Act
        var (status, said, _) = Verify(archive);

        // Assert
        said.ShouldBe(
            "FM001.FOR is not what the archive has.\n"
            + "FM200.DAT is in the archive and is not kept.\n"
            + "FM200.FOR is not what the archive has, its doubled first line taken off.\n"
            + "EXTRA.FOR is kept and is not in the archive.\n"
            + "The suite kept is not the archive at https://example.org/suite.tar: 4 of 3 files differ.\n");
        status.ShouldBe(ConformanceCommand.Differed);
    }

    [Fact]
    public void Run_WhenTheArchiveIsNotTheOneNamed_ShouldRefuseItByItsHash()
    {
        // Arrange
        var archive = MakeArchive(("FM001.FOR", Single));
        Describe(MakeArchive(("FM001.FOR", Doubled)));
        Keep("FM001.FOR", Single);

        // Act
        var (status, said, wrong) = Verify(archive);

        // Assert
        status.ShouldBe(ConformanceCommand.Differed);
        said.ShouldBeEmpty();
        wrong.ShouldContain("has the SHA-256 hash");
    }

    [Fact]
    public void Run_WhenTheSuiteDoesNotSayWhereItIsFrom_ShouldSaySoAndFetchNothing()
    {
        // Act
        var (status, _, wrong) = Verify([]);

        // Assert
        status.ShouldBe(ConformanceCommand.Differed);
        wrong.ShouldStartWith($"The folder {Path.Combine(_root, "suite")} has no source.json");
        Directory.Exists(Path.Combine(_root, "work")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("      PROGRAM P\n\n      PROGRAM P\n      END\n", "      PROGRAM P\n      END\n")]
    [InlineData("      PROGRAM P\r\n\r\n      program  p   \r\n      END\r\n", "      PROGRAM P\r\n\r\n      program  p   \r\n      END\r\n")]
    [InlineData("      PROGRAM P\n\n      PROGRAM Q\n      END\n", "      PROGRAM P\n\n      PROGRAM Q\n      END\n")]
    [InlineData("\n\n\n      END\n", "\n\n\n      END\n")]
    [InlineData("      PROGRAM P\n", "      PROGRAM P\n")]
    [InlineData("", "")]
    public void TakeOffDoubledFirstLine_WhenTheFirstLineIsOrIsNotTheThird_ShouldTakeTheFirstTwoOffOnlyWhereItIs(string file, string expected)
    {
        // Act: letters are compared as they are, so another case is another line.
        var taken = SuiteVerifier.TakeOffDoubledFirstLine(Encoding.ASCII.GetBytes(file));

        // Assert
        Encoding.ASCII.GetString(taken).ShouldBe(expected);
    }

    private (int Status, string Said, string Wrong) Verify(byte[] archive)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        using var handler = new ArchiveHandler(archive);
        var status = SuiteVerifier.Run(
            new VerifyOptions { Suite = Path.Combine(_root, "suite"), Work = Path.Combine(_root, "work") }, output, error, handler);
        return (status, output.ToString(), error.ToString());
    }

    private void Describe(byte[] archive) => Keep(
        VerifyOptions.SourceFileName,
        $$"""{ "path": ".", "url": "https://example.org/suite.tar", "sha256": "{{Convert.ToHexStringLower(SHA256.HashData(archive))}}" }""");

    private void Keep(string name, string text) => File.WriteAllText(Path.Combine(_root, "suite", name), text);

    private static byte[] MakeArchive(params (string Name, string Text)[] files)
    {
        using var stream = new MemoryStream();
        using (var tar = new TarWriter(stream, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.ASCII.GetBytes(text)) });
            }
        }

        return stream.ToArray();
    }

    // Answers any request with the archive, in place of the network.
    private sealed class ArchiveHandler(byte[] archive) : HttpMessageHandler
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
            new(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }
}
