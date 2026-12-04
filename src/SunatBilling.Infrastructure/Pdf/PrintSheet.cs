using System.Globalization;
using SunatBilling.Domain.Taxes;

namespace SunatBilling.Infrastructure.Pdf;

// Every text of the printed representation, shared by the page and the ticket layouts
internal sealed class PrintSheet
{
    private const string DateFormat = "yyyy-MM-dd";

    private PrintSheet(PrintableDocument source, string? consultationUrl)
    {
        var content = source.Content;
        var issuer = source.Issuer;

        Currency = SymbolOf(content.Currency);
        TradeName = issuer.TradeName is null || issuer.TradeName == issuer.LegalName ? null : issuer.TradeName;
        LegalName = issuer.LegalName;
        Ruc = issuer.Ruc;
        Address = string.Join(
            ", ",
            new[] { issuer.AddressLine, issuer.Urbanization, issuer.District, issuer.Province, issuer.Department }
                .Where(p => !string.IsNullOrWhiteSpace(p)));
        Establishment = EstablishmentOf(content);
        Title = TitleOf(content.DocumentType);
        Number = DocumentNumbers.Format(content.Series, content.Number);
        Mark = source.StatusMark;
        Notices = NoticesOf(source);
        Details = DetailsOf(content);
        Rows = content.Lines.Select(l => Row(content, l)).ToList();
        Installments = content.Installments
            .Select((i, index) => new PrintInstallment($"Cuota {index + 1}", Date(i.DueDate), $"{Currency} {Money(i.Amount)}"))
            .ToList();
        Totals = TotalsOf(content);
        Legends = LegendsOf(content);
        DigestValue = source.DigestValue;
        QrContent = source.QrContent;
        Representation = $"Representación impresa de la {Title.ToLowerInvariant()}.";
        Consultation = consultationUrl is null
            ? "El emisor no tiene consulta en línea configurada; solicítale el archivo XML de este comprobante."
            : $"Consulta tu comprobante en:\n{consultationUrl}";
    }

    public string Currency { get; }
    public string? TradeName { get; }
    public string LegalName { get; }
    public string Ruc { get; }
    public string Address { get; }
    public IReadOnlyList<string> Establishment { get; }
    public string Title { get; }
    public string Number { get; }

    // Status of a document that is not valid, null once accepted
    public string? Mark { get; }

    // Warnings that must be seen: status of the document and test environment
    public IReadOnlyList<string> Notices { get; }

    // Label and value pairs about the sale and the buyer
    public IReadOnlyList<(string Label, string Value)> Details { get; }
    public IReadOnlyList<PrintRow> Rows { get; }
    public IReadOnlyList<PrintInstallment> Installments { get; }
    public IReadOnlyList<(string Label, string Value)> Totals { get; }
    public IReadOnlyList<string> Legends { get; }
    public string DigestValue { get; }
    public string QrContent { get; }
    public string Representation { get; }
    public string Consultation { get; }

    public static PrintSheet From(PrintableDocument source, string? consultationUrl) => new(source, consultationUrl);

    private static string SymbolOf(string currency) => currency == "USD" ? "US$" : "S/";

    private static string Money(decimal value) => value.ToString("#,##0.00", CultureInfo.InvariantCulture);

    private static string Date(DateOnly value) => value.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static string TitleOf(string documentType) => documentType switch
    {
        DocumentTypes.Invoice => "FACTURA ELECTRÓNICA",
        DocumentTypes.Receipt => "BOLETA DE VENTA ELECTRÓNICA",
        DocumentTypes.CreditNote => "NOTA DE CRÉDITO ELECTRÓNICA",
        _ => "NOTA DE DÉBITO ELECTRÓNICA"
    };

    // Catalog 06
    private static string IdentityName(string type) => type switch
    {
        "6" => "RUC",
        "1" => "DNI",
        "4" => "Carnet de extranjería",
        "7" => "Pasaporte",
        _ => "Doc. de identidad"
    };

    // Without a branch the code goes right under the issuer address, which is printed once
    private static List<string> EstablishmentOf(DocumentContent content)
    {
        if (content.Branch is not { } branch)
        {
            return [$"Establecimiento: {content.EstablishmentCode}"];
        }

        var lines = new List<string> { $"Sucursal: {branch.Name} (establecimiento {content.EstablishmentCode})" };
        if (branch.Address is not null)
        {
            lines.Add(branch.Address);
        }

        return lines;
    }

    private static List<string> NoticesOf(PrintableDocument source)
    {
        var notices = new List<string>();
        if (source.StatusMark is not null)
        {
            notices.Add($"{source.StatusMark} - {source.StatusDetail}");
        }

        if (source.IsTestEnvironment)
        {
            notices.Add("AMBIENTE DE PRUEBAS (BETA) - SIN VALOR TRIBUTARIO");
        }

        return notices;
    }

    private static List<(string Label, string Value)> DetailsOf(DocumentContent content)
    {
        var customer = content.Customer;
        var anonymous = customer.DocumentType == "-" || customer.DocumentNumber.All(c => c == '0');
        var details = new List<(string, string)>
        {
            ("Fecha de emisión", Date(content.IssueDate)),
            ("Hora de emisión", content.IssueTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
            ("Moneda", content.Currency == "USD" ? "Dólares americanos (USD)" : "Soles (PEN)"),
            ("Cliente", customer.Name),
            anonymous ? ("Documento", "Sin documento") : (IdentityName(customer.DocumentType), customer.DocumentNumber)
        };
        if (customer.Address is not null)
        {
            details.Add(("Dirección", customer.Address));
        }

        if (content.Note is { } note)
        {
            var affected = DocumentNumbers.Format(note.AffectedSeries, note.AffectedNumber);
            details.Add(("Documento que modifica", $"{TitleOf(note.AffectedDocumentType)} {affected}"));
            details.Add(("Motivo", $"{note.ReasonCode} - {note.Reason}"));
        }

        if (content.Installments.Count > 0)
        {
            var credit = Money(content.Installments.Sum(i => i.Amount));
            details.Add(("Forma de pago", $"Crédito, monto pendiente {SymbolOf(content.Currency)} {credit}"));
        }
        else if (!DocumentTypes.IsNote(content.DocumentType))
        {
            details.Add(("Forma de pago", "Contado"));
        }

        return details;
    }

    private static List<(string Label, string Value)> TotalsOf(DocumentContent content)
    {
        var totals = content.Totals;
        return
        [
            ("Op. Gravada", Money(totals.TaxableAmount)),
            ("Op. Exonerada", Money(totals.ExemptAmount)),
            ("Op. Inafecta", Money(totals.UnaffectedAmount)),
            ("Op. Gratuita", Money(totals.FreeAmount)),
            ("Descuentos (inc. IGV)", Money(content.Lines.Sum(l => DiscountOf(content, l.Amounts)))),
            (string.Create(CultureInfo.InvariantCulture, $"IGV ({content.IgvRate * 100:0.##}%)"), Money(totals.IgvAmount)),
            ("Importe Total", Money(totals.TotalAmount))
        ];
    }

    private static List<string> LegendsOf(DocumentContent content)
    {
        var legends = new List<string> { AmountInWords.Convert(content.Totals.TotalAmount, content.Currency) };
        if (content.Lines.All(l => l.Amounts.TaxType == TaxType.Free))
        {
            legends.Add("TRANSFERENCIA GRATUITA DE UN BIEN Y/O SERVICIO PRESTADO GRATUITAMENTE");
        }

        return legends;
    }

    // Price and discount are printed on the same basis as the line amount (IGV included)
    private static decimal Factor(DocumentContent content, LineAmounts amounts) =>
        amounts.TaxType == TaxType.Taxed ? 1m + content.IgvRate : 1m;

    // A discount given with IGV included is printed as given, deriving it back can differ by a cent
    private static decimal DiscountOf(DocumentContent content, LineAmounts amounts)
    {
        // The XML of a note has no line discount, it carries the net price instead
        if (DocumentTypes.IsNote(content.DocumentType))
        {
            return 0m;
        }

        var factor = Factor(content, amounts);
        return content.PricesIncludeIgv || factor == 1m
            ? Math.Round(amounts.Discount, 2, MidpointRounding.AwayFromZero)
            : Math.Round(amounts.BaseDiscount * factor, 2, MidpointRounding.AwayFromZero);
    }

    // Same price the XML declares, with up to its ten decimals
    private static decimal UnitPriceOf(DocumentContent content, LineAmounts amounts)
    {
        if (amounts.TaxType == TaxType.Free || (DocumentTypes.IsNote(content.DocumentType) && amounts.Discount > 0m))
        {
            return amounts.ReferenceUnitPrice;
        }

        return content.PricesIncludeIgv ? amounts.UnitPrice : Domain.Common.Money.RoundUnit(amounts.UnitPrice * Factor(content, amounts));
    }

    private static PrintRow Row(DocumentContent content, DocumentLine line)
    {
        var amounts = line.Amounts;
        var isFree = amounts.TaxType == TaxType.Free;
        var discount = DiscountOf(content, amounts);
        return new PrintRow(
            line.Code,
            isFree ? $"{line.Description} (GRATUITO)" : line.Description,
            amounts.Quantity.ToString("0.##########", CultureInfo.InvariantCulture),
            line.UnitCode,
            UnitPriceOf(content, amounts).ToString("0.00########", CultureInfo.InvariantCulture),
            Money(discount),
            discount != 0m,
            Money(isFree ? 0m : amounts.Total));
    }
}
