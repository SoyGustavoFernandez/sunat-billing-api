using PdfSharp.Drawing;

namespace SunatBilling.Infrastructure.Pdf;

// Measures, wraps and draws text so nothing can leave its box
internal sealed class Typesetter : IDisposable
{
    private const double LineFactor = 1.25;

    private readonly XGraphics _measure =
        XGraphics.CreateMeasureContext(new XSize(1000, 1000), XGraphicsUnit.Point, XPageDirection.Downwards);

    private readonly Dictionary<(double, bool), XFont> _fonts = [];
    private readonly Dictionary<(XFont, char), double> _widths = [];

    public XFont Font(double size, bool bold = false)
    {
        if (!_fonts.TryGetValue((size, bold), out var font))
        {
            font = new XFont(SystemFontResolver.Family, size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
            _fonts[(size, bold)] = font;
        }

        return font;
    }

    public static double LineHeight(XFont font) => font.Size * LineFactor;

    public double Width(string text, XFont font) => text.Sum(c => Width(c, font));

    // Breaks at spaces, a word wider than the box is cut by characters
    public List<string> Wrap(string text, XFont font, double width)
    {
        var buffer = new LineBuffer(width, c => Width(c, font));
        foreach (var paragraph in text.Replace('\t', ' ').Split('\n'))
        {
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                buffer.Add(word);
            }

            buffer.Close();
        }

        return buffer.Lines;
    }

    // Smaller font for values that can not be wrapped, such as amounts
    public XFont Fit(string text, XFont font, double width)
    {
        var needed = Width(text, font);
        return needed <= width ? font : Font(font.Size * width / needed, font.Bold);
    }

    public static void Draw(XGraphics graphics, string text, XFont font, double x, double y, double width, XStringFormat? format = null) =>
        graphics.DrawString(text, font, XBrushes.Black, new XRect(x, y, width, LineHeight(font)), format ?? XStringFormats.TopLeft);

    // A stack of wrapped lines as one block
    public Block Paragraph(string text, XFont font, double x, double width, XStringFormat? format = null)
    {
        var lines = Wrap(text, font, width);
        var height = LineHeight(font);
        return new Block(lines.Count * height, (graphics, y) =>
        {
            for (var i = 0; i < lines.Count; i++)
            {
                Draw(graphics, lines[i], font, x, y + (i * height), width, format);
            }
        });
    }

    public void Dispose() => _measure.Dispose();

    private double Width(char c, XFont font)
    {
        if (!_widths.TryGetValue((font, c), out var width))
        {
            width = _measure.MeasureString(c.ToString(), font).Width;
            _widths[(font, c)] = width;
        }

        return width;
    }
}
