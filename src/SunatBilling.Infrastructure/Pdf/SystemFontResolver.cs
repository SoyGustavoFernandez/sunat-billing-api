using PdfSharp.Fonts;

namespace SunatBilling.Infrastructure.Pdf;

// Serves one sans serif family from the operating system, no font is redistributed
public sealed class SystemFontResolver : IFontResolver
{
    public const string Family = "Billing";

    // A font lacking any of these would silently print Spanish text with question marks
    private const string Required = "ABCXYZabcxyz0123456789/.$áéíóúüñÁÉÍÓÚÜÑ¿¡°ºª©";

    private const string Regular = "regular";
    private const string Bold = "bold";

    private readonly byte[] _regular;
    private readonly byte[] _bold;
    private readonly HashSet<int> _regularCoverage;
    private readonly HashSet<int> _boldCoverage;

    public SystemFontResolver(PdfOptions options)
    {
        (RegularPath, _regular, _regularCoverage) = Load(
            "Pdf__RegularFontPath",
            options.RegularFontPath,
            [.. WindowsFont("arial.ttf"),
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf"]);
        (BoldPath, _bold, _boldCoverage) = Load(
            "Pdf__BoldFontPath",
            options.BoldFontPath,
            [.. WindowsFont("arialbd.ttf"),
            "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"]);
    }

    public string RegularPath { get; }

    public string BoldPath { get; }

    // Both faces must draw it, text is cleaned before knowing whether it prints in bold
    public bool HasGlyph(int codePoint) => _regularCoverage.Contains(codePoint) && _boldCoverage.Contains(codePoint);

    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? Bold : Regular, false, italic);

    public byte[] GetFont(string faceName) => faceName == Bold ? _bold : _regular;

    // Only on Windows, elsewhere the folder is empty and a bare file name would match the working directory
    private static string[] WindowsFont(string file)
    {
        var folder = OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.Fonts) : string.Empty;
        return folder.Length == 0 ? [] : [Path.Combine(folder, file)];
    }

    // A configured path is never replaced by a system font, a typo must be noticed
    private static (string Path, byte[] Font, HashSet<int> Coverage) Load(string setting, string? configured, string[] wellKnown)
    {
        var path = string.IsNullOrWhiteSpace(configured)
            ? Array.Find(wellKnown, File.Exists)
                ?? throw new InvalidOperationException($"No TrueType font found, set {setting}.")
            : configured;

        byte[] font;
        HashSet<int>? coverage;
        try
        {
            font = File.ReadAllBytes(path);
            coverage = TrueTypeCoverage.Read(font);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new InvalidOperationException($"Cannot read the TrueType font '{path}', check {setting}.", ex);
        }

        // Without a Unicode cmap it is not a usable TrueType file, such as a collection or a web font
        if (coverage is null)
        {
            throw new InvalidOperationException($"The file '{path}' is not a TrueType font with a Unicode cmap, check {setting}.");
        }

        return Required.All(c => coverage.Contains(c))
            ? (path, font, coverage)
            : throw new InvalidOperationException($"The font '{path}' lacks characters of Spanish text, check {setting}.");
    }
}
