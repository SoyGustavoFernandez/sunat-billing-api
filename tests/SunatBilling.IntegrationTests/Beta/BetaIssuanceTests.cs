using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using SunatBilling.IntegrationTests.Support;
using Xunit.Abstractions;

namespace SunatBilling.IntegrationTests.Beta;

[Trait("Category", "SunatBeta")]
public sealed class BetaIssuanceTests(ITestOutputHelper output)
{
    [SunatBetaFact]
    public async Task Issue_DocumentsNotesAndVoids_SunatBetaAcceptsAllWithCodeZero()
    {
        await using var beta = await BetaApi.StartAsync();
        var number = Random.Shared.Next(100_000, 9_000_000);
        var invoiceSeries = $"F{Random.Shared.Next(100, 999)}";
        var receiptSeries = $"B{Random.Shared.Next(100, 999)}";

        var invoice = TestTenant.Invoice($"beta-invoice-{number}", invoiceSeries, "01", 11.80m, 3m, number);
        var receipt = TestTenant.Invoice($"beta-receipt-{number}", receiptSeries, "03", 5.50m, 2m, number);
        var evidence = new List<BetaEvidence>
        {
            await beta.IssueAsync("/api/v1/documents/invoices", invoice, "Factura gravada"),
            await beta.IssueAsync("/api/v1/documents/invoices", receipt, "Boleta de venta")
        };
        var note = TestTenant.Note($"beta-note-{number}", evidence[0].Document, 11.80m, invoiceSeries);
        note["number"] = number;
        evidence.Add(await beta.IssueAsync("/api/v1/documents/credit-notes", note, "Nota de crédito"));

        var debit = TestTenant.Note($"beta-debit-{number}", evidence[0].Document, 5.90m, invoiceSeries, "02");
        debit["number"] = number;
        debit["reason"] = "AUMENTO EN EL VALOR";
        evidence.Add(await beta.IssueAsync("/api/v1/documents/debit-notes", debit, "Nota de débito"));

        // A second invoice without notes is the one voided, together with the receipt
        var toVoid = TestTenant.Invoice($"beta-void-invoice-{number}", invoiceSeries, "01", 23.60m, 1m, number + 1);
        var voidedInvoice = await beta.IssueAsync("/api/v1/documents/invoices", toVoid, "Factura que luego se da de baja");
        evidence.Add(voidedInvoice);
        evidence.AddRange(await beta.VoidAsync(voidedInvoice, evidence[1]));
        evidence.AddRange(await CreditSaleWithCorrectionAsync(beta, invoiceSeries, number + 2));

        BetaEvidenceWriter.Write(evidence);
        Report(evidence);

        evidence.Should().OnlyContain(e => e.ResponseCode == "0");
        foreach (var item in evidence.Where(e => e.Ticket is null))
        {
            CdrIdentity(item).Should().Be(($"R-{item.FileStem}.xml", item.FullNumber));
        }
    }

    // A credit invoice with every tax type and non Latin-1 text, then reason 13, and mixed credit and debit notes
    private static async Task<List<BetaEvidence>> CreditSaleWithCorrectionAsync(BetaApi beta, string series, int number)
    {
        const string Hard = "Añejo 5° “doble” ‘simple’ – € Ω";
        var sale = TestTenant.Invoice($"beta-credit-{number}", series, "01", 100m, 1m, number);
        ((JsonArray)sale["lines"]!).Add(Affected("exempt", 10m));
        ((JsonArray)sale["lines"]!).Add(Affected("unaffected", 4.45m));
        ((JsonArray)sale["lines"]!).Add(Affected("free", 2m));
        sale["lines"]![0]!["description"] = Hard;
        sale["customer"]!["name"] = "COMPAÑÍA “EL NIÑO” S.A.C.";
        sale["paymentTerms"] = Terms((50m, 30), (50m, 60));
        var invoice = await beta.IssueAsync("/api/v1/documents/invoices", sale, "Factura al crédito con todas las afectaciones");

        var correction = TestTenant.Note($"beta-nc13-{number}", invoice.Document, 1m, series, "13");
        correction["number"] = number + 1;
        correction["reason"] = "Corrección de cuotas: " + Hard;
        correction.Remove("lines");
        correction.Remove("pricesIncludeIgv");
        correction["paymentTerms"] = Terms((30m, 15), (40m, 45), (44.45m, 75));
        var corrected = await beta.IssueAsync("/api/v1/documents/credit-notes", correction, "Nota de crédito motivo 13");

        var evidence = new List<BetaEvidence> { invoice, corrected };
        foreach (var (url, reason, title) in new[]
        {
            ("/api/v1/documents/credit-notes", "07", "Nota de crédito mixta sobre factura al crédito"),
            ("/api/v1/documents/debit-notes", "02", "Nota de débito mixta sobre factura al crédito")
        })
        {
            var note = TestTenant.Note($"beta-mixed-{reason}-{number}", invoice.Document, 1m, series, reason);
            note["number"] = number + 2;
            note["reason"] = "Devolución parcial " + Hard;
            ((JsonArray)note["lines"]!).Add(Affected("exempt", 1m));
            ((JsonArray)note["lines"]!).Add(Affected("unaffected", 1m));
            ((JsonArray)note["lines"]!).Add(Affected("free", 1m));
            evidence.Add(await beta.IssueAsync(url, note, title));
        }

        return evidence;
    }

    private static JsonObject Terms(params (decimal Amount, int Days)[] installments) => new()
    {
        ["type"] = "credit",
        ["installments"] = new JsonArray(installments
            .Select(i => (JsonNode)new JsonObject
            {
                ["amount"] = i.Amount,
                ["dueDate"] = DateTime.UtcNow.AddHours(-5).AddDays(i.Days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            })
            .ToArray())
    };

    // Entry name and ReferenceID of the CDR: SUNAT must name the document exactly as the API does
    private static (string File, string? Reference) CdrIdentity(BetaEvidence evidence)
    {
        using var zip = new ZipArchive(new MemoryStream(evidence.CdrZip!));
        var entry = zip.Entries.Single(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
        using var source = entry.Open();
        var reference = XDocument.Load(source).Descendants().FirstOrDefault(e => e.Name.LocalName == "ReferenceID")?.Value;
        return (entry.Name, reference);
    }

    // The shape of a credit note reason 13 over an invoice that is exempt only
    [SunatBetaFact]
    public async Task Issue_InstallmentCorrectionOfAnExemptInvoice_SunatBetaAccepts()
    {
        await using var beta = await BetaApi.StartAsync();
        var number = Random.Shared.Next(100_000, 9_000_000);
        var series = $"F{Random.Shared.Next(100, 999)}";
        var sale = TestTenant.Invoice($"beta-exempt-{number}", series, "01", 50m, 1m, number);
        sale["lines"]![0]!["taxType"] = "exempt";
        sale["paymentTerms"] = Terms((50m, 30));
        var invoice = await beta.IssueAsync("/api/v1/documents/invoices", sale, "Factura exonerada al crédito");
        var correction = TestTenant.Note($"beta-exempt-nc13-{number}", invoice.Document, 1m, series, "13");
        correction.Remove("lines");
        correction.Remove("pricesIncludeIgv");
        correction["number"] = number;
        correction["paymentTerms"] = Terms((50m, 45));

        var result = await beta.IssueAsync("/api/v1/documents/credit-notes", correction, "Nota 13 exonerada");

        Report([invoice, result]);
        invoice.ResponseCode.Should().Be("0", invoice.Description);
        result.ResponseCode.Should().Be("0", result.Description);
    }

    // The shortest and single line texts the API lets through, which SUNAT must take without observations
    [SunatBetaFact]
    public async Task Issue_ShortestTextsTheApiAccepts_SunatBetaAcceptsWithoutObservations()
    {
        await using var beta = await BetaApi.StartAsync();
        var number = Random.Shared.Next(100_000, 9_000_000);
        var series = $"F{Random.Shared.Next(100, 999)}";
        var sale = TestTenant.Invoice($"beta-min-{number}", series, "01", 11.80m, 1m, number);
        sale["customer"]!["name"] = "ABC";
        sale["customer"]!["address"] = "A";
        sale["lines"]![0]!["description"] = "A";
        sale["lines"]![0]!["code"] = " A ";
        var invoice = await beta.IssueAsync("/api/v1/documents/invoices", sale, "Textos mínimos");
        var note = TestTenant.Note($"beta-min-nc-{number}", invoice.Document, 1m, series);
        note["number"] = number;
        note["reason"] = "A";
        var credit = await beta.IssueAsync("/api/v1/documents/credit-notes", note, "Motivo mínimo");
        var other = TestTenant.Invoice($"beta-min-void-{number}", series, "01", 11.80m, 1m, number + 1);
        var voided = await beta.VoidAsync("ABC", await beta.IssueAsync("/api/v1/documents/invoices", other, "Para baja"));

        Report([invoice, credit, .. voided]);
        new[] { invoice, credit, voided[0] }.Should().OnlyContain(e => e.ResponseCode == "0" && e.Notes.Length == 0);
    }

    // A number of one or two digits is where padded and unpadded forms differ the most
    [SunatBetaFact]
    public async Task Issue_ShortNumber_SunatBetaNamesItAsTheApiDoes()
    {
        await using var beta = await BetaApi.StartAsync();
        var series = $"F{(char)('A' + Random.Shared.Next(26))}{Random.Shared.Next(10, 99)}";
        var number = Random.Shared.Next(1, 99);

        var result = await beta.IssueAsync(
            "/api/v1/documents/invoices", TestTenant.Invoice($"beta-short-{series}-{number}", series, "01", 11.80m, 1m, number), "Número corto");

        Report([result]);
        result.ResponseCode.Should().Be("0", result.Description);
        result.FullNumber.Should().Be($"{series}-{number}");
        CdrIdentity(result).Should().Be(($"R-{result.FileStem}.xml", result.FullNumber));
    }

    [SunatBetaFact]
    public async Task Issue_MixedAffectationsWithDiscount_SunatBetaAccepts()
    {
        await using var beta = await BetaApi.StartAsync();
        var number = Random.Shared.Next(100_000, 9_000_000);
        var mixed = TestTenant.Invoice($"beta-mixed-{number}", $"F{Random.Shared.Next(100, 999)}", "01", 0.50m, 7.333m, number);
        var lines = (JsonArray)mixed["lines"]!;
        var discounted = TestTenant.Line(33.33m, 3m);
        discounted["discount"] = 7.77m;
        lines.Add(discounted);
        lines.Add(Affected("exempt", 10m));
        lines.Add(Affected("unaffected", 4.45m));
        lines.Add(Affected("free", 2m));

        var result = await beta.IssueAsync("/api/v1/documents/invoices", mixed, "Factura mixta");

        Report([result]);
        result.ResponseCode.Should().Be("0", result.Description);
    }

    [SunatBetaFact]
    public async Task Issue_TaxedLineSoSmallThatIgvIsZero_SunatBetaAccepts()
    {
        await using var beta = await BetaApi.StartAsync();
        var number = Random.Shared.Next(100_000, 9_000_000);
        var tiny = TestTenant.Invoice($"beta-tiny-{number}", $"B{Random.Shared.Next(100, 999)}", "03", 0.02m, 1m, number);

        var result = await beta.IssueAsync("/api/v1/documents/invoices", tiny, "Boleta de 0.02");

        Report([result]);
        result.ResponseCode.Should().Be("0", result.Description);
    }

    private static JsonObject Affected(string taxType, decimal price)
    {
        var line = TestTenant.Line(price);
        line["taxType"] = taxType;
        return line;
    }

    private void Report(IEnumerable<BetaEvidence> evidence)
    {
        foreach (var item in evidence)
        {
            output.WriteLine($"{item.Title}: {item.FullNumber} {item.Status} {item.ResponseCode} {item.Description} {item.Notes}");
        }
    }
}
