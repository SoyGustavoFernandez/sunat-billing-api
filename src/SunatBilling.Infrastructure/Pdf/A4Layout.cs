using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunatBilling.Infrastructure.Pdf;

// A4 pages: issuer and number box on every page, repeated table headers, totals kept together
internal sealed class A4Layout(PrintSheet sheet, Typesetter type)
{
    private const double PageWidth = 595.276;
    private const double PageHeight = 841.89;
    private const double Margin = 36;
    private const double Width = PageWidth - (2 * Margin);
    private const double Bottom = PageHeight - Margin - 18;
    private const double BoxWidth = 190;
    private const double Padding = 3;
    private const double QrSize = 99.2;
    private const int UnitColumn = 1;
    private const int DescriptionColumn = 2;

    // Quantity, unit, description, unit price, discount and amount
    private static readonly double[] Columns = [48, 38, Width - 292, 70, 62, 74];
    private static readonly XPen Line = new(XColors.Black, 0.5);

    private readonly List<List<(Block Block, double Y)>> _pages = [];
    private Block _header = Block.Space(0);
    private double _y;

    public void Write(PdfDocument pdf, QrImage qr)
    {
        _header = Header();
        NewPage();
        foreach (var notice in sheet.Notices)
        {
            Add(Notice(notice));
        }

        foreach (var (label, value) in sheet.Details)
        {
            Add(Detail(label, value));
        }

        Add(Block.Space(8));
        Table(ItemHeader(), sheet.Rows.Select(Item).ToList());
        if (sheet.Installments.Count > 0)
        {
            Add(Block.Space(8));
            Table(
                InstallmentRow("Cuota", "Vencimiento", "Monto", type.Font(9, true)),
                sheet.Installments.Select(i => InstallmentRow(i.Label, i.DueDate, i.Amount, type.Font(9))).ToList());
        }

        Add(Block.Space(8));
        Add(Block.Stack([Totals(), Block.Space(10), Footer(qr)]));
        Print(pdf);
    }

    // The header row is repeated on each page and never left alone at the foot of one
    private void Table(Block header, IReadOnlyList<Block> rows)
    {
        EnsureRoom(header.Height + (rows.Count > 0 ? rows[0].Height : 0));
        Add(header);
        foreach (var row in rows)
        {
            if (_y + row.Height > Bottom)
            {
                NewPage();
                Add(header);
            }

            Add(row);
        }
    }

    private void NewPage()
    {
        _pages.Add([(_header, Margin)]);
        _y = Margin + _header.Height;
    }

    private void EnsureRoom(double height)
    {
        if (_y + height > Bottom)
        {
            NewPage();
        }
    }

    private void Add(Block block)
    {
        EnsureRoom(block.Height);
        _pages[^1].Add((block, _y));
        _y += block.Height;
    }

    private void Print(PdfDocument pdf)
    {
        for (var i = 0; i < _pages.Count; i++)
        {
            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(PageWidth);
            page.Height = XUnit.FromPoint(PageHeight);
            using var graphics = XGraphics.FromPdfPage(page);
            foreach (var (block, y) in _pages[i])
            {
                block.Draw(graphics, y);
            }

            var footer = string.Create(CultureInfo.InvariantCulture, $"{sheet.Number} - Página {i + 1} de {_pages.Count}");
            Typesetter.Draw(graphics, footer, type.Font(8), Margin, PageHeight - Margin - 8, Width, XStringFormats.TopRight);

            // Drawn last so no table fill hides it
            if (sheet.Mark is not null)
            {
                Watermark(graphics, sheet.Mark);
            }
        }
    }

    private void Watermark(XGraphics graphics, string text)
    {
        var font = type.Fit(text, type.Font(60, true), 640);
        var brush = new XSolidBrush(XColor.FromArgb(60, 200, 0, 0));
        var center = new XPoint(PageWidth / 2, PageHeight / 2);
        graphics.RotateAtTransform(-45, center);
        graphics.DrawString(text, font, brush, center, XStringFormats.Center);
    }

    // The issuer on the left and the fiscal box on the right, the body starts below the taller one
    private Block Header()
    {
        var leftWidth = Width - BoxWidth - 14;
        Block Left(string text, double size, bool bold = false)
        {
            return type.Paragraph(text, type.Font(size, bold), Margin, leftWidth);
        }

        List<Block> left = sheet.TradeName is null
            ? [Left(sheet.LegalName, 13, true)]
            : [Left(sheet.TradeName, 13, true), Left(sheet.LegalName, 10)];
        left.Add(Left(sheet.Address, 9));
        left.AddRange(sheet.Establishment.Select(e => Left(e, 9)));
        var issuer = Block.Stack(left);

        var x = PageWidth - Margin - BoxWidth;
        Block Boxed(string text, double size)
        {
            return type.Paragraph(text, type.Font(size, true), x + 6, BoxWidth - 12, XStringFormats.TopCenter);
        }

        var box = Block.Stack(
        [
            Block.Space(8), Boxed($"R.U.C. {sheet.Ruc}", 13), Block.Space(4), Boxed(sheet.Title, 12), Block.Space(4),
            Boxed(sheet.Number, 13), Block.Space(8)
        ]);

        return new Block(Math.Max(issuer.Height, box.Height) + 12, (graphics, y) =>
        {
            issuer.Draw(graphics, y);
            graphics.DrawRectangle(new XPen(XColors.Black, 1.2), x, y, BoxWidth, box.Height);
            box.Draw(graphics, y);
        });
    }

    private Block Notice(string text)
    {
        var paragraph = type.Paragraph(text, type.Font(11, true), Margin + 6, Width - 12, XStringFormats.TopCenter);
        return new Block(paragraph.Height + 12, (graphics, y) =>
        {
            graphics.DrawRectangle(new XPen(XColors.Black, 1.5), Margin, y, Width, paragraph.Height + 6);
            paragraph.Draw(graphics, y + 3);
        });
    }

    private Block Detail(string label, string value)
    {
        var bold = type.Font(9, true);

        // As wide as the longest label, which depends on the installed font
        var labelWidth = Math.Max(122, sheet.Details.Max(d => type.Width(d.Label + ":", bold)) + 8);
        var text = type.Paragraph(value, type.Font(9), Margin + labelWidth, Width - labelWidth);
        return new Block(text.Height + 1, (graphics, y) =>
        {
            Typesetter.Draw(graphics, label + ":", bold, Margin, y, labelWidth);
            text.Draw(graphics, y);
        });
    }

    private Block ItemHeader() =>
        TableRow(["Cantidad", "Unidad", "Descripción", "P. unitario", "Descuento", "Importe"], type.Font(9, true), XBrushes.Gainsboro);

    private Block Item(PrintRow row)
    {
        var description = row.Code is null ? row.Description : $"{row.Description} (Cód. {row.Code})";
        return TableRow([row.Quantity, row.Unit, description, row.UnitPrice, row.Discount, row.Amount], type.Font(9), null);
    }

    // The description column wraps, the others shrink to fit their width
    private Block TableRow(string[] cells, XFont font, XBrush? fill)
    {
        var lines = type.Wrap(cells[DescriptionColumn], font, Columns[DescriptionColumn] - (2 * Padding));
        var line = Typesetter.LineHeight(font);
        var height = (lines.Count * line) + (2 * Padding);
        return new Block(height, (graphics, y) =>
        {
            if (fill is not null)
            {
                graphics.DrawRectangle(fill, Margin, y, Width, height);
            }

            var x = Margin;
            for (var i = 0; i < cells.Length; i++)
            {
                graphics.DrawRectangle(Line, x, y, Columns[i], height);
                var inner = Columns[i] - (2 * Padding);
                if (i == DescriptionColumn)
                {
                    for (var n = 0; n < lines.Count; n++)
                    {
                        Typesetter.Draw(graphics, lines[n], font, x + Padding, y + Padding + (n * line), inner);
                    }
                }
                else
                {
                    DrawValue(graphics, cells[i], font, new XPoint(x + Padding, y + Padding), inner, i == UnitColumn);
                }

                x += Columns[i];
            }
        });
    }

    private void DrawValue(XGraphics graphics, string value, XFont font, XPoint at, double width, bool left)
    {
        var format = left ? XStringFormats.TopLeft : XStringFormats.TopRight;
        Typesetter.Draw(graphics, value, type.Fit(value, font, width), at.X, at.Y, width, format);
    }

    private Block InstallmentRow(string label, string date, string amount, XFont font)
    {
        var height = Typesetter.LineHeight(font) + 4;
        return new Block(height, (graphics, y) =>
        {
            var x = Margin;
            foreach (var (text, width, format) in new[]
            {
                (label, 80d, XStringFormats.TopLeft), (date, 90d, XStringFormats.TopLeft), (amount, 110d, XStringFormats.TopRight)
            })
            {
                graphics.DrawRectangle(Line, x, y, width, height);
                Typesetter.Draw(graphics, text, type.Fit(text, font, width - 8), x + 4, y + 2, width - 8, format);
                x += width;
            }
        });
    }

    // Amount in words on the left, the totals table ending under the amount column on the right
    private Block Totals()
    {
        const double labelWidth = 120;
        const double currencyWidth = 28;
        const double valueWidth = 74;
        const double rowHeight = 15;
        var x = PageWidth - Margin - labelWidth - currencyWidth - valueWidth;
        var words = Block.Stack(sheet.Legends.Select(l => type.Paragraph(l, type.Font(9, true), Margin, x - Margin - 14)).ToList());

        return new Block(Math.Max(sheet.Totals.Count * rowHeight, words.Height), (graphics, y) =>
        {
            words.Draw(graphics, y + 2);
            for (var i = 0; i < sheet.Totals.Count; i++)
            {
                var (label, value) = sheet.Totals[i];
                var font = type.Font(9, i == sheet.Totals.Count - 1);
                var top = y + (i * rowHeight);
                graphics.DrawRectangle(Line, x, top, labelWidth, rowHeight);
                graphics.DrawRectangle(Line, x + labelWidth, top, currencyWidth + valueWidth, rowHeight);
                Typesetter.Draw(graphics, label, font, x + 4, top + 2, labelWidth - 8);
                Typesetter.Draw(graphics, sheet.Currency, font, x + labelWidth + 4, top + 2, currencyWidth);
                var space = valueWidth - Padding;
                Typesetter.Draw(
                    graphics, value, type.Fit(value, font, space), x + labelWidth + currencyWidth, top + 2, space, XStringFormats.TopRight);
            }
        });
    }

    private Block Footer(QrImage qr)
    {
        var x = Margin + QrSize + 12;
        var width = Width - QrSize - 12;
        Block Text(string text, bool bold = false)
        {
            return type.Paragraph(text, type.Font(9, bold), x, width);
        }

        List<Block> lines =
        [
            Block.Space(8), Text("Valor Resumen:", true), Text(sheet.DigestValue), Block.Space(6),
            Text(sheet.Representation), Text(sheet.Consultation), Block.Space(6)
        ];
        lines.AddRange(sheet.Notices.Select(n => Text(n, true)));
        var text = Block.Stack(lines);

        return new Block(Math.Max(QrSize, text.Height), (graphics, y) =>
        {
            qr.Draw(graphics, Margin, y, QrSize, 8);
            text.Draw(graphics, y);
        });
    }
}
