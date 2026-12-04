using Microsoft.Extensions.Options;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace SunatBilling.Infrastructure.Pdf;

// Printed representation with QR, on A4 or on a thermal roll
public sealed class PdfRenderer : IPdfRenderer
{
    private static readonly Lock FontLock = new();

    private readonly PdfOptions _options;

    public PdfRenderer(IOptions<PdfOptions> options)
    {
        _options = options.Value;
        lock (FontLock)
        {
            GlobalFontSettings.FontResolver ??= new SystemFontResolver(_options);
        }
    }

    public byte[] Render(PrintableDocument document, PdfFormat format)
    {
        var sheet = PrintSheet.From(Printable(document), _options.ConsultationUrlFor(document.Issuer.Ruc));
        using var pdf = new PdfDocument();
        pdf.Info.Title = $"{sheet.Title} {sheet.Number}";
        using var type = new Typesetter();
        using var qr = new QrImage(sheet.QrContent);
        switch (format)
        {
            case PdfFormat.Ticket80:
                TicketLayout.Roll80(sheet, type).Write(pdf, qr);
                break;
            case PdfFormat.Ticket58:
                TicketLayout.Roll58(sheet, type).Write(pdf, qr);
                break;
            default:
                new A4Layout(sheet, type).Write(pdf, qr);
                break;
        }

        using var stream = new MemoryStream();
        pdf.Save(stream, false);
        return stream.ToArray();
    }

    // Free text as it will be printed, the XML and the QR keep the original
    private static PrintableDocument Printable(PrintableDocument source)
    {
        var font = (SystemFontResolver)GlobalFontSettings.FontResolver!;
        string Clean(string value)
        {
            return PdfText.Clean(value, font.HasGlyph);
        }

        string? Optional(string? value)
        {
            return value is null ? null : Clean(value);
        }

        var content = source.Content;
        var issuer = source.Issuer;
        var customer = content.Customer;
        return source with
        {
            Content = content with
            {
                Customer = customer with
                {
                    DocumentNumber = Clean(customer.DocumentNumber),
                    Name = Clean(customer.Name),
                    Address = Optional(customer.Address)
                },
                Lines = content.Lines
                    .Select(l => l with { Code = Optional(l.Code), UnitCode = Clean(l.UnitCode), Description = Clean(l.Description) })
                    .ToList(),
                Note = content.Note is null ? null : content.Note with { Reason = Clean(content.Note.Reason) },
                Branch = content.Branch is null ? null : new Branch(Clean(content.Branch.Name), Optional(content.Branch.Address))
            },
            Issuer = issuer with
            {
                LegalName = Clean(issuer.LegalName),
                TradeName = Optional(issuer.TradeName),
                AddressLine = Clean(issuer.AddressLine),
                Urbanization = Optional(issuer.Urbanization),
                District = Clean(issuer.District),
                Province = Clean(issuer.Province),
                Department = Clean(issuer.Department)
            }
        };
    }
}
