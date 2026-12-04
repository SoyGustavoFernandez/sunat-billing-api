using System.Buffers.Binary;
using Microsoft.Extensions.Options;
using SunatBilling.Infrastructure.Pdf;

namespace SunatBilling.UnitTests;

public sealed class SystemFontResolverTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("fonts-");

    public void Dispose() => _folder.Delete(true);

    private string Save(string name, byte[] content)
    {
        var path = Path.Combine(_folder.FullName, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    // Smallest file the coverage reader accepts: a cmap with one format 4 segment per range
    private static byte[] Font(params (int Start, int End)[] ranges)
    {
        var segments = ranges.Append((Start: 0xFFFF, End: 0xFFFF)).ToArray();
        var size = segments.Length * 2;

        // Table directory with the single cmap entry, then the cmap header and its 3/1 record
        var words = new List<int> { 0x0001, 0x0000, 1, 0, 0, 0 };
        words.AddRange([0x636D, 0x6170, 0, 0, 0, 28, 0, 0]);
        words.AddRange([0, 1, 3, 1, 0, 12]);
        words.AddRange([4, 16 + (size * 4), 0, size, 0, 0, 0]);
        words.AddRange(segments.Select(s => s.End));
        words.Add(0);
        words.AddRange(segments.Select(s => s.Start));
        words.AddRange(segments.Select(_ => 1));
        words.AddRange(segments.Select(_ => 0));

        var font = new byte[words.Count * 2];
        for (var i = 0; i < words.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(i * 2), (ushort)words[i]);
        }

        return font;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Constructor_ConfiguredPathDoesNotExist_FailsNamingTheSetting(bool bold)
    {
        var missing = Path.Combine(_folder.FullName, "typo.ttf");
        var options = bold ? new PdfOptions { BoldFontPath = missing } : new PdfOptions { RegularFontPath = missing };

        var create = () => new SystemFontResolver(options);

        create.Should().Throw<InvalidOperationException>().WithMessage($"*typo.ttf*{(bold ? "Pdf__BoldFontPath" : "Pdf__RegularFontPath")}*");
    }

    [Fact]
    public void Constructor_FileThatIsNotAFont_FailsNamingTheSetting()
    {
        var options = new PdfOptions { RegularFontPath = Save("text.ttf", "not a font at all"u8.ToArray()) };

        var create = () => new SystemFontResolver(options);

        create.Should().Throw<InvalidOperationException>().WithMessage("*Pdf__RegularFontPath*");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Constructor_ZeroFilledFile_FailsNamingThePathAndTheSetting(bool bold)
    {
        var path = Save("zeros.ttf", new byte[4096]);
        var options = bold ? new PdfOptions { BoldFontPath = path } : new PdfOptions { RegularFontPath = path };

        var create = () => new SystemFontResolver(options);

        create.Should().Throw<InvalidOperationException>()
            .WithMessage($"*zeros.ttf*{(bold ? "Pdf__BoldFontPath" : "Pdf__RegularFontPath")}*");
    }

    [Fact]
    public void Constructor_FontWithoutSpanishCharacters_IsRefused()
    {
        var options = new PdfOptions { BoldFontPath = Save("ascii.ttf", Font((0x20, 0x7E))) };

        var create = () => new SystemFontResolver(options);

        create.Should().Throw<InvalidOperationException>().WithMessage("*lacks characters*Pdf__BoldFontPath*");
    }

    [Fact]
    public void HasGlyph_CharacterOnlyOneFaceDraws_IsFalse()
    {
        var resolver = new SystemFontResolver(new PdfOptions
        {
            RegularFontPath = Save("wide.ttf", Font((0x20, 0x2600))),
            BoldFontPath = Save("narrow.ttf", Font((0x20, 0xFF)))
        });

        resolver.HasGlyph('ñ').Should().BeTrue();
        resolver.HasGlyph('Ω').Should().BeFalse();
    }

    [Fact]
    public void CheckFonts_SystemFonts_Passes()
    {
        var check = () => PdfRenderer.CheckFonts(Options.Create(new PdfOptions()));

        check.Should().NotThrow();
    }
}
