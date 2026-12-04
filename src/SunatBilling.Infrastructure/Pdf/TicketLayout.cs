using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunatBilling.Infrastructure.Pdf;

// Thermal roll: one page as tall as its content, black only, inside the printable width of the head
internal sealed class TicketLayout
{
    // One dot of a 203 dpi head
    private const double Dot = 72d / 203d;
    private const double Millimetre = 72d / 25.4;

    // Tallest page PDF viewers accept, only an enormous sale needs a second one
    private const double MaxHeight = 14400;
    private const double Top = 3 * Millimetre;
    private const double Tail = 8 * Millimetre;

    private readonly PrintSheet _sheet;
    private readonly Typesetter _type;
    private readonly double _paper;
    private readonly double _x;
    private readonly double _width;
    private readonly int _qrDots;
    private readonly XFont _small;
    private readonly XFont _text;
    private readonly XFont _bold;
    private readonly XFont _large;

    private TicketLayout(PrintSheet sheet, Typesetter type, double paper, double printable, double size, int qrDots)
    {
        _sheet = sheet;
        _type = type;
        _paper = paper * Millimetre;
        _width = printable * Millimetre;
        _x = (_paper - _width) / 2;
        _qrDots = qrDots;
        _small = type.Font(size - 0.5);
        _text = type.Font(size);
        _bold = type.Font(size, true);
        _large = type.Font(size + 1.5, true);
    }

    // Paper and printable widths are the usual ones of 80 mm and 58 mm point of sale printers
    public static TicketLayout Roll80(PrintSheet sheet, Typesetter type) => new(sheet, type, 80, 72, 8, 5);

    public static TicketLayout Roll58(PrintSheet sheet, Typesetter type) => new(sheet, type, 58, 48, 7, 4);

    public void Write(PdfDocument pdf, QrImage qr)
    {
        var pages = new List<List<Block>> { new() };
        var height = Top + Tail;
        foreach (var block in Blocks(qr))
        {
            if (height + block.Height > MaxHeight && pages[^1].Count > 0)
            {
                pages.Add([]);
                height = Top + Tail;
            }

            pages[^1].Add(block);
            height += block.Height;
        }

        foreach (var blocks in pages)
        {
            var content = Block.Stack(blocks);
            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(_paper);
            page.Height = XUnit.FromPoint(Top + content.Height + Tail);
            using var graphics = XGraphics.FromPdfPage(page);
            content.Draw(graphics, Top);
        }
    }

    private List<Block> Blocks(QrImage qr)
    {
        var blocks = new List<Block>();
        if (_sheet.TradeName is not null)
        {
            blocks.Add(Centered(_sheet.TradeName, _large));
        }

        blocks.Add(Centered(_sheet.LegalName, _bold));
        blocks.Add(Centered($"RUC {_sheet.Ruc}", _bold));
        blocks.Add(Centered(_sheet.Address, _small));
        blocks.AddRange(_sheet.Establishment.Select(e => Centered(e, _small)));
        blocks.Add(Separator());
        blocks.Add(Centered(_sheet.Title, _large));
        blocks.Add(Centered(_sheet.Number, _large));
        blocks.AddRange(_sheet.Notices.Select(Notice));
        blocks.Add(Separator());
        blocks.AddRange(_sheet.Details.Select(d => Left($"{d.Label}: {d.Value}", _text)));
        blocks.Add(Separator());
        blocks.Add(Pair("Cant. x P. unitario", $"Importe {_sheet.Currency}", _bold));
        blocks.Add(Block.Space(2));
        blocks.AddRange(_sheet.Rows.Select(Item));
        blocks.Add(Separator());
        blocks.AddRange(_sheet.Totals.Select((t, i) =>
            Pair(t.Label, $"{_sheet.Currency} {t.Value}", i == _sheet.Totals.Count - 1 ? _large : _text)));
        blocks.Add(Block.Space(3));
        blocks.AddRange(_sheet.Legends.Select(l => Left(l, _text)));

        if (_sheet.Installments.Count > 0)
        {
            blocks.Add(Separator());
            blocks.Add(Left("Cuotas", _bold));
            blocks.AddRange(_sheet.Installments.Select(i => Pair($"{i.Label}  {i.DueDate}", i.Amount, _text)));
        }

        blocks.Add(Separator());
        blocks.Add(Code(qr));
        blocks.Add(Centered("Valor Resumen:", _bold));
        blocks.Add(Centered(_sheet.DigestValue, _small));
        blocks.Add(Block.Space(3));
        blocks.Add(Centered(_sheet.Representation, _small));
        blocks.Add(Centered(_sheet.Consultation, _small));
        blocks.AddRange(_sheet.Notices.Select(Notice));
        return blocks;
    }

    private Block Left(string text, XFont font) => _type.Paragraph(text, font, _x, _width);

    private Block Centered(string text, XFont font) => _type.Paragraph(text, font, _x, _width, XStringFormats.TopCenter);

    private Block Separator() => new(8, (graphics, y) =>
        graphics.DrawLine(new XPen(XColors.Black, 2 * Dot) { DashStyle = XDashStyle.Dash }, _x, y + 4, _x + _width, y + 4));

    // A framed banner survives monochrome printing, unlike a coloured watermark
    private Block Notice(string text)
    {
        var paragraph = _type.Paragraph(text, _bold, _x + 4, _width - 8, XStringFormats.TopCenter);
        return new Block(paragraph.Height + 10, (graphics, y) =>
        {
            var pen = new XPen(XColors.Black, 4 * Dot);
            graphics.DrawRectangle(pen, _x + (2 * Dot), y + 3, _width - (4 * Dot), paragraph.Height + 4);
            paragraph.Draw(graphics, y + 5);
        });
    }

    // Label on the left and value on the right, the value drops to its own line when both do not fit
    private Block Pair(string left, string right, XFont font)
    {
        var valueFont = _type.Fit(right, font, _width);
        var value = _type.Width(right, valueFont);
        var lines = _type.Wrap(left, font, _width);
        var fits = _type.Width(lines[^1], font) + value + 6 <= _width;
        var height = Typesetter.LineHeight(font);
        return new Block((lines.Count + (fits ? 0 : 1)) * height, (graphics, y) =>
        {
            for (var i = 0; i < lines.Count; i++)
            {
                Typesetter.Draw(graphics, lines[i], font, _x, y + (i * height), _width);
            }

            var row = fits ? lines.Count - 1 : lines.Count;
            Typesetter.Draw(graphics, right, valueFont, _x, y + (row * height), _width, XStringFormats.TopRight);
        });
    }

    private Block Item(PrintRow row)
    {
        var parts = new List<Block> { Left(row.Description, _text) };
        if (row.Code is not null)
        {
            parts.Add(Left($"Cód. {row.Code}", _small));
        }

        parts.Add(Pair($"{row.Quantity} {row.Unit} x {row.UnitPrice}", row.Amount, _text));
        if (row.HasDiscount)
        {
            parts.Add(Left($"Descuento: {row.Discount}", _small));
        }

        parts.Add(Block.Space(3));
        return Block.Stack(parts);
    }

    // Whole printer dots per module keep the edges sharp, SUNAT caps the symbol at 6 cm
    private Block Code(QrImage qr)
    {
        var room = Math.Min(_width, 60 * Millimetre);
        var dots = Math.Max(1, Math.Min(_qrDots, (int)(room / (qr.Modules * Dot))));
        var size = qr.Modules * dots * Dot;
        var x = Math.Round((_paper - size) / 2 / Dot) * Dot;
        return new Block(size + 4, (graphics, y) => qr.Draw(graphics, x, y, size, dots));
    }
}
