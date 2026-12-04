using PdfSharp.Fonts;

namespace SunatBilling.Infrastructure.Pdf;

// Serves one sans serif family from the operating system, no font is redistributed
public sealed class SystemFontResolver : IFontResolver
{
    public const string Family = "Billing";

    private const string Regular = "regular";
    private const string Bold = "bold";

    private readonly byte[] _regular;
    private readonly byte[] _bold;
    private readonly HashSet<int>? _coverage;

    public SystemFontResolver(PdfOptions options)
    {
        var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        _regular = Read(
            options.RegularFontPath,
            Path.Combine(fonts, "arial.ttf"),
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf");
        _bold = Read(
            options.BoldFontPath,
            Path.Combine(fonts, "arialbd.ttf"),
            "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf");
        _coverage = TrueTypeCoverage.Read(_regular);
    }

    public bool HasGlyph(int codePoint) => _coverage?.Contains(codePoint) ?? true;

    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? Bold : Regular, false, italic);

    public byte[] GetFont(string faceName) => faceName == Bold ? _bold : _regular;

    private static byte[] Read(params string?[] candidates)
    {
        var path = Array.Find(candidates, c => !string.IsNullOrWhiteSpace(c) && File.Exists(c))
            ?? throw new InvalidOperationException("No TrueType font found, set Pdf__RegularFontPath and Pdf__BoldFontPath.");
        return File.ReadAllBytes(path);
    }
}
