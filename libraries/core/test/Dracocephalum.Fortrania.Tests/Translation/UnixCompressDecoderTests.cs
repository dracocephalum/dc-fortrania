using System.Formats.Tar;
using System.Text;
using Dracocephalum.Fortrania.Translation;
using Shouldly;

namespace Dracocephalum.Fortrania.Tests.Translation;

public class UnixCompressDecoderTests
{
    [Fact]
    public void Decompress_WhenGivenAnArchiveTheFormatsOwnWriterMade_ShouldGiveWhatWasCompressed()
    {
        // Arrange: an archive made by a program that writes the format,
        // of one file whose lines are made here again. It is long enough
        // for its codes to widen several times.
        var expected = new StringBuilder();
        long seed = 12345;
        for (var line = 1; line <= 1500; line++)
        {
            seed = ((seed * 1103515245) + 12345) % 2147483648;
            expected.Append(System.Globalization.CultureInfo.InvariantCulture, $"LINE {line} OF A FILE THAT REPEATS ITSELF AND THEN DOES NOT {seed % 1000003}\n");
        }

        using var archive = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Translation", "Archives", "lines.tar.Z"));
        using var expanded = new MemoryStream();

        // Act
        UnixCompressDecoder.Decompress(archive, expanded);

        // Assert
        expanded.Position = 0;
        using var reader = new TarReader(expanded);
        var entry = reader.GetNextEntry().ShouldNotBeNull();
        entry.Name.ShouldBe("sample.txt");
        using var text = new StreamReader(entry.DataStream.ShouldNotBeNull());
        text.ReadToEnd().ShouldBe(expected.ToString());
        reader.GetNextEntry().ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(300)]
    [InlineData(70_000)]
    [InlineData(1_500_000)]
    public void Decompress_WhenGivenWhatWasCompressed_ShouldGiveItBack(int length)
    {
        // Arrange: bytes that repeat in part and in part do not, so that
        // strings are found and the table fills: a million and a half of
        // them fill it to its last code, of sixteen bits.
        var data = new byte[length];
        var random = new Random(length);
        for (var index = 0; index < length; index++)
        {
            data[index] = index % 7 < 4 ? (byte)('A' + (index % 23)) : (byte)random.Next(256);
        }

        using var compressed = new MemoryStream(UnixCompressEncoder.Compress(data));
        using var expanded = new MemoryStream();

        // Act
        UnixCompressDecoder.Decompress(compressed, expanded);

        // Assert
        expanded.ToArray().AsSpan().SequenceEqual(data).ShouldBeTrue();
    }

    [Theory]
    [InlineData(new byte[] { 0x1F, 0x8B, 0x08 }, "The file does not begin as one the compress program wrote does.")]
    [InlineData(new byte[] { 0x1F }, "The file does not begin as one the compress program wrote does.")]
    [InlineData(new byte[] { 0x1F, 0x9D, 0x91 }, "The file says its codes are up to 17 bits wide; they are 9 to 16.")]
    [InlineData(new byte[] { 0x1F, 0x9D, 0x90, 0x01, 0x03 }, "The compressed file begins with a code that is no byte.")]
    [InlineData(new byte[] { 0x1F, 0x9D, 0x90, 0x41, 0x58, 0x02 }, "The compressed file has a code that nothing before it defines.")]
    public void Decompress_WhenTheFileIsNotOneTheProgramWrote_ShouldSayWhy(byte[] file, string expected)
    {
        // Arrange
        using var input = new MemoryStream(file);
        using var output = new MemoryStream();

        // Act & Assert
        Should.Throw<InvalidDataException>(() => UnixCompressDecoder.Decompress(input, output)).Message.ShouldBe(expected);
    }
}
