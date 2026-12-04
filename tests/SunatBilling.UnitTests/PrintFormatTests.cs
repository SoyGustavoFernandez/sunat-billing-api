using Microsoft.Extensions.Options;
using QRCoder;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Documents;
using SunatBilling.Application.Options;
using SunatBilling.Domain.Documents;
using SunatBilling.Domain.Enums;
using SunatBilling.Domain.Taxes;
using SunatBilling.Infrastructure.Pdf;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace SunatBilling.UnitTests;

public class PrintFormatTests
{
    private const double Millimetre = 72d / 25.4;
    private const double Dot = 72d / 203d;
    private const string Digest = "DIGEST+VALUE/0123456789abcdefghij=";

    private static readonly string LongName = new string('M', 90) + " " + string.Concat(Enumerable.Repeat("CORPORACION LARGA ", 6)) + "S.A.C.";

    private static byte[] Render(
        PdfFormat format,
        DocumentContent content,
        Issuer? issuer = null,
        string? mark = null,
        bool test = false,
        PdfOptions? options = null,
        string? url = null)
    {
        var renderer = new PdfRenderer(Options.Create(options ?? new PdfOptions()));
        return renderer.Render(new PrintableDocument(content, issuer ?? TestData.Issuer, Digest, "20000000001|01|F001|1|", mark, test, ConsultationUrl: url), format);
    }

    private static DocumentContent WithLines(int count, string type = "01")
    {
        var amounts = Enumerable.Range(0, count)
            .Select(_ => TaxCalculator.Calculate(new LineInput(2m, 12.5m, 0m, TaxType.Taxed), true, 0.18m)).ToList();
        return TestData.Content(type) with
        {
            Lines = amounts.Select((a, i) => new DocumentLine { Description = $"ITEM{i + 1}", UnitCode = "NIU", Amounts = a }).ToList(),
            Totals = TaxCalculator.Totals(amounts)
        };
    }

    private static DocumentContent Stress(int count)
    {
        var content = WithLines(count);
        var lines = content.Lines.ToList();
        lines[0] = lines[0] with { Description = new string('X', 300), Code = new string('C', 30) };
        return content with
        {
            Lines = lines,
            Customer = content.Customer with { Name = LongName, Address = new string('D', 200) },
            Branch = new Branch(new string('S', 100), new string('A', 200))
        };
    }

    private static Issuer LongIssuer() => TestData.Issuer with
    {
        LegalName = LongName,
        TradeName = new string('W', 100),
        AddressLine = new string('R', 200)
    };

    private static string Text(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join(' ', document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    // Wrapped words are glued back, so a missing character shows as a missing text
    private static string Glued(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Concat(document.GetPages().SelectMany(p => p.Letters).Select(l => l.Value)).Replace(" ", string.Empty);
    }

    private static Word Single(Page page, string text) => page.GetWords().Single(w => w.Text == text);

    [Theory]
    [InlineData(PdfFormat.A4, 595.28)]
    [InlineData(PdfFormat.Ticket80, 226.77)]
    [InlineData(PdfFormat.Ticket58, 164.41)]
    public void Render_Format_UsesTheRealPaperWidth(PdfFormat format, double width)
    {
        using var document = PdfDocument.Open(Render(format, TestData.Content()));

        document.GetPage(1).Width.Should().BeApproximately(width, 0.5);
    }

    [Theory]
    [InlineData(PdfFormat.Ticket80, 80, 72)]
    [InlineData(PdfFormat.Ticket58, 58, 48)]
    [Obsolete]
    public void Render_LongTicket_IsOnePageAsTallAsItsContentInsideThePrintableWidth(PdfFormat format, double paper, double printable)
    {
        var margin = (paper - printable) / 2 * Millimetre;

        using var document = PdfDocument.Open(Render(format, Stress(80), LongIssuer(), "RECHAZADO", true));
        using var shorter = PdfDocument.Open(Render(format, WithLines(1)));

        document.NumberOfPages.Should().Be(1);
        var page = document.GetPage(1);
        page.Height.Should().BeGreaterThan(shorter.GetPage(1).Height + 1000);
        var letters = page.Letters.Where(l => l.Value.Trim().Length > 0).ToList();
        letters.Min(l => l.GlyphRectangle.Left).Should().BeGreaterThanOrEqualTo(margin - 0.5);
        letters.Max(l => l.GlyphRectangle.Right).Should().BeLessThanOrEqualTo((paper * Millimetre) - margin + 0.5);
        letters.Min(l => l.GlyphRectangle.Bottom).Should().BeInRange(8 * Millimetre, 14 * Millimetre);
        (page.Height - letters.Max(l => l.GlyphRectangle.Top)).Should().BeLessThan(8 * Millimetre);
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_LongTextsAndWordsWithoutSpaces_PrintsEveryCharacter(PdfFormat format)
    {
        var text = Glued(Render(format, Stress(1), LongIssuer()));

        foreach (var expected in new[]
        {
            new string('X', 300), new string('C', 30), new string('M', 90), new string('W', 100), new string('R', 200),
            new string('D', 200), new string('S', 100), new string('A', 200), Digest
        })
        {
            text.Should().Contain(expected);
        }
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_Invoice_PrintsIssuerBuyerTotalsAndLegends(PdfFormat format)
    {
        var text = Text(Render(format, TestData.Content()));

        foreach (var expected in new[]
        {
            "BOTICA DE PRUEBA", "EMPRESA DE PRUEBA S.A.C.", "20000000001", "AV. DE PRUEBA 123", "Establecimiento: 0000", "F001-1",
            "2026-12-03", "10:15:00", "RUC: 20123456786", "Forma de pago", "Contado", "Op. Gravada", "Op. Exonerada", "Op. Inafecta",
            "Op. Gratuita", "Descuentos", "IGV (18%)", "Importe Total", "SON CIENTO DIECIOCHO CON 00/100 SOLES", "Valor Resumen:",
            "Representación impresa de la factura electrónica.", "no tiene consulta en línea"
        })
        {
            // Line breaks differ per paper width, so spaces are ignored
            Glued(Render(format, TestData.Content())).Should().Contain(expected.Replace(" ", string.Empty), expected);
        }

        text.Should().NotContain("SIN VALIDEZ").And.NotContain("PRUEBAS");
    }

    [Theory]
    [InlineData("1", "12345678", "DNI: 12345678")]
    [InlineData("4", "X1234567", "Carnet de extranjería: X1234567")]
    [InlineData("7", "P1234567", "Pasaporte: P1234567")]
    [InlineData("0", "00000000", "Documento: Sin documento")]
    public void Render_Receipt_NamesTheIdentityDocument(string type, string number, string expected)
    {
        var content = TestData.Content("03") with { Customer = new Customer(type, number, "CLIENTE", null) };

        Text(Render(PdfFormat.Ticket80, content)).Should().Contain(expected);
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_Note_PrintsTheAffectedDocumentAndTheInstallments(PdfFormat format)
    {
        var content = TestData.Content("07") with
        {
            Note = new NoteInfo("01", "F001", 3, "13", "NUEVAS CUOTAS"),
            Installments = [new Installment(18m, new DateOnly(2027, 1, 4)), new Installment(100m, new DateOnly(2027, 2, 4))]
        };

        var text = Glued(Render(format, content));

        text.Should().Contain("F001-3").And.NotContain("F001-00").And.Contain("13-NUEVASCUOTAS").And.Contain("Crédito")
            .And.Contain("Cuota2").And.Contain("2027-02-04").And.Contain("100.00");
    }

    private static DocumentContent OneLine(string type, LineInput input, bool includesIgv = true)
    {
        var amounts = TaxCalculator.Calculate(input, includesIgv, 0.18m);
        return TestData.Content(type) with
        {
            PricesIncludeIgv = includesIgv,
            Lines = [new DocumentLine { Description = "ITEM", UnitCode = "NIU", Amounts = amounts }],
            Totals = TaxCalculator.Totals([amounts])
        };
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_TinyUnitPrice_PrintsEveryDecimalOfTheXml(PdfFormat format)
    {
        var content = OneLine("01", new LineInput(10000000m, 0.0000123449m, 0m, TaxType.Taxed));

        var text = Glued(Render(format, content));

        text.Should().Contain("0.0000123449").And.Contain("123.45");
    }

    [Fact]
    public void Render_PriceWithoutIgv_PrintsTheReferencePriceOfTheXml()
    {
        var content = OneLine("01", new LineInput(3m, 0.0000000100m, 0m, TaxType.Taxed), false);

        Glued(Render(PdfFormat.A4, content)).Should().Contain("0.0000000118");
    }

    [Theory]
    [InlineData("07", PdfFormat.A4)]
    [InlineData("07", PdfFormat.Ticket58)]
    [InlineData("08", PdfFormat.Ticket80)]
    public void Render_NoteWithLineDiscount_PrintsTheNetPriceWithoutDiscount(string type, PdfFormat format)
    {
        var content = OneLine(type, new LineInput(3m, 10m, 5m, TaxType.Exempt));

        var text = Glued(Render(format, content));

        text.Should().Contain("8.3333333333").And.Contain("25.00").And.NotContain("5.00Importe").And.NotContain("Descuento:")
            .And.Contain("Descuentos(inc.IGV)").And.NotContain("10.00");
    }

    [Fact]
    public void Render_InvoiceWithLineDiscount_KeepsTheGrossPriceAndTheDiscount()
    {
        var content = OneLine("01", new LineInput(3m, 10m, 5m, TaxType.Taxed));

        Text(Render(PdfFormat.Ticket80, content)).Should().Contain("x 10.00").And.Contain("Descuento: 5.00");
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_UnicodeSpaces_PrintsThemAsPlainSpaces(PdfFormat format)
    {
        var content = TestData.Content() with { Customer = new Customer("6", "20123456786", "ALFA\u3000BETA\u2003GAMMA\u202FDELTA", null) };

        var text = Text(Render(format, content));

        text.Should().NotContain("?").And.Contain("ALFA BETA GAMMA DELTA");
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_WithoutBranch_PrintsTheIssuerAddressOnceAboveTheEstablishment(PdfFormat format)
    {
        var text = Glued(Render(format, TestData.Content()));

        text.Split("AV.DEPRUEBA123").Should().HaveCount(2);
        text.IndexOf("Establecimiento:0000", StringComparison.Ordinal)
            .Should().BeGreaterThan(text.IndexOf("AV.DEPRUEBA123", StringComparison.Ordinal));
    }

    [Fact]
    public void Render_A4Note_KeepsTheLongestLabelApartFromItsValue()
    {
        var content = TestData.Content("07") with { Note = new NoteInfo("01", "F001", 3, "13", "NUEVAS CUOTAS") };

        using var document = PdfDocument.Open(Render(PdfFormat.A4, content));

        var words = document.GetPage(1).GetWords().ToList();
        var label = words.Single(w => w.Text == "modifica:").BoundingBox;
        var value = words.Where(w => Math.Abs(w.BoundingBox.Bottom - label.Bottom) < 3 && w.BoundingBox.Left > label.Left)
            .Min(w => w.BoundingBox.Left);
        value.Should().BeGreaterThan(label.Right + 4);
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_NotValidInTestEnvironment_SaysSoInEveryFormat(PdfFormat format)
    {
        var text = Glued(Render(format, TestData.Content(), mark: "ANULADO", test: true));

        text.Should().Contain("ANULADO-SINVALIDEZTRIBUTARIA").And.Contain("AMBIENTEDEPRUEBAS(BETA)-SINVALORTRIBUTARIO");
    }

    [Fact]
    public void Render_ConsultationUrl_UsesTheIssuerOverrideBeforeTheGlobalOne()
    {
        var options = new PdfOptions { ConsultationUrl = "https://global.example/c" };

        Text(Render(PdfFormat.A4, TestData.Content(), options: options)).Should().Contain("https://global.example/c");
        options.Tenants[TestData.Issuer.Ruc] = new PdfTenantOptions { ConsultationUrl = "https://own.example/c" };

        Text(Render(PdfFormat.A4, TestData.Content(), options: options)).Should().Contain("https://own.example/c").And.NotContain("global");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("https://comprobantes.example/consulta", true)]
    [InlineData("comprobantes.example", false)]
    [InlineData("javascript:alert(1)", false)]
    public void IsValid_ConsultationUrl_MustBeHttp(string? url, bool expected) =>
        new PdfOptions { ConsultationUrl = url }.IsValid(false).Should().Be(expected);

    [Fact]
    public void IsValid_HttpConfiguredUrl_OnlyWhereHttpIsAllowed()
    {
        var options = new PdfOptions();
        options.Tenants[TestData.Issuer.Ruc] = new PdfTenantOptions { ConsultationUrl = "http://botica.example" };

        options.IsValid(true).Should().BeTrue();
        options.IsValid(false).Should().BeFalse();
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_TenantConsultationUrl_ReplacesTheFallbackAndWinsOverConfiguration(PdfFormat format)
    {
        var options = new PdfOptions { ConsultationUrl = "https://global.example/c" };

        var text = Glued(Render(format, TestData.Content(), options: options, url: "https://tenant.example/c"));

        text.Should().Contain("Consultatucomprobanteen:https://tenant.example/c")
            .And.NotContain("global.example").And.NotContain("notieneconsulta");
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_WithoutAnyConsultationUrl_AsksForTheXml(PdfFormat format)
    {
        var text = Glued(Render(format, TestData.Content()));

        text.Should().Contain("notieneconsultaenlíneaconfigurada").And.NotContain("Consultatucomprobante").And.NotContain("https://");
    }

    [Theory]
    [InlineData(PdfFormat.A4, 36)]
    [InlineData(PdfFormat.Ticket80, 4 * Millimetre)]
    [InlineData(PdfFormat.Ticket58, 5 * Millimetre)]
    [Obsolete]
    public void Render_LongestConsultationUrl_WrapsInsideThePageWithoutLosingCharacters(PdfFormat format, double margin)
    {
        const string prefix = "https://botica.example/";
        var url = prefix + new string('W', 200 - prefix.Length);

        var pdf = Render(format, TestData.Content(), url: url);

        Glued(pdf).Should().Contain(url);
        using var document = PdfDocument.Open(pdf);
        foreach (var page in document.GetPages())
        {
            var letters = page.Letters.Where(l => l.Value.Trim().Length > 0).ToList();
            letters.Min(l => l.GlyphRectangle.Left).Should().BeGreaterThanOrEqualTo(margin - 0.5);
            letters.Max(l => l.GlyphRectangle.Right).Should().BeLessThanOrEqualTo(page.Width - margin + 0.5);
            letters.Min(l => l.GlyphRectangle.Bottom).Should().BeGreaterThan(0);
            letters.Max(l => l.GlyphRectangle.Top).Should().BeLessThan(page.Height);
        }
    }

    [Theory]
    [InlineData(PdfFormat.A4)]
    [InlineData(PdfFormat.Ticket80)]
    [InlineData(PdfFormat.Ticket58)]
    public void Render_AnnexBranch_PrintsItsEstablishmentCode(PdfFormat format)
    {
        var content = TestData.Content() with
        {
            EstablishmentCode = "0001",
            Branch = new Branch("Sucursal Miraflores", "AV. LARCO 500, MIRAFLORES")
        };

        var text = Glued(Render(format, content));

        text.Should().Contain("SucursalMiraflores(establecimiento0001)").And.Contain("AV.LARCO500,MIRAFLORES")
            .And.NotContain("establecimiento0000");
    }

    [Fact]
    [Obsolete]
    public void Render_A4WithLongIssuerAndManyPages_KeepsTheFiscalBoxAtTheTopRightOfEveryPage()
    {
        using var document = PdfDocument.Open(Render(PdfFormat.A4, Stress(120), LongIssuer()));
        using var shorter = PdfDocument.Open(Render(PdfFormat.A4, WithLines(1)));

        document.NumberOfPages.Should().BeGreaterThan(2);
        var expected = Single(shorter.GetPage(1), "R.U.C.").BoundingBox;
        foreach (var page in document.GetPages())
        {
            var ruc = Single(page, "R.U.C.").BoundingBox;
            ruc.Left.Should().BeApproximately(expected.Left, 0.5);
            ruc.Top.Should().BeApproximately(expected.Top, 0.5);
            ruc.Left.Should().BeGreaterThan(page.Width / 2);
            ruc.Top.Should().BeGreaterThan(page.Height - 70);
            var number = page.GetWords().First(w => w.Text == "F001-1").BoundingBox;
            number.Left.Should().BeGreaterThan(page.Width / 2);
            number.Bottom.Should().BeGreaterThan(page.Height - 130);

            // Nothing of the item table is above or beside the box
            var headers = page.GetWords().Where(w => w.Text == "Cantidad").ToList();
            headers.Should().OnlyContain(h => h.BoundingBox.Top < number.Bottom);
            page.Letters.Min(l => l.GlyphRectangle.Bottom).Should().BeGreaterThan(30);
        }
    }

    [Fact]
    public void Render_A4WithManyPages_RepeatsTheTableHeaderAndKeepsTheTotalsTogether()
    {
        for (var count = 20; count <= 50; count++)
        {
            using var document = PdfDocument.Open(Render(PdfFormat.A4, WithLines(count)));
            var pages = document.GetPages().ToList();

            foreach (var page in pages.Where(p => p.GetWords().Any(w => w.Text.StartsWith("ITEM", StringComparison.Ordinal))))
            {
                var header = Single(page, "Cantidad").BoundingBox;
                page.GetWords().Where(w => w.Text.StartsWith("ITEM", StringComparison.Ordinal))
                    .Should().OnlyContain(w => w.BoundingBox.Top < header.Bottom, $"{count} lines");
            }

            var totals = pages.Single(p => p.GetWords().Any(w => w.Text == "Gravada")).GetWords().Select(w => w.Text).ToList();
            totals.Should().Contain("Exonerada").And.Contain("Inafecta").And.Contain("Gratuita").And.Contain("Descuentos")
                .And.Contain("Importe").And.Contain("Resumen:", $"{count} lines");
        }
    }

    [Fact]
    public void Render_A4Totals_AlignsLabelsAndAmountsInColumns()
    {
        using var document = PdfDocument.Open(Render(PdfFormat.A4, WithLines(3)));
        var words = document.GetPage(1).GetWords().ToList();
        var first = words.Single(w => w.Text == "Gravada").BoundingBox;
        var last = words.Single(w => w.Text == "Total").BoundingBox;

        var amounts = words.Where(w => w.BoundingBox.Left > first.Right && w.BoundingBox.Top <= first.Top + 1
            && w.BoundingBox.Bottom >= last.Bottom - 1 && w.Text.Contains('.')).ToList();

        amounts.Should().HaveCount(7);
        amounts.Select(w => w.BoundingBox.Right).Should().OnlyContain(r => Math.Abs(r - amounts[0].BoundingBox.Right) < 1);

        // Same right edge as the amount column of the item table
        var column = words.First(w => w.Text == "Importe").BoundingBox.Right;
        amounts[0].BoundingBox.Right.Should().BeApproximately(column, 1.5);
    }

    [Theory]
    [InlineData(PdfFormat.Ticket80, 5)]
    [InlineData(PdfFormat.Ticket58, 4)]
    public void Render_TicketQr_UsesWholePrinterDotsPerModule(PdfFormat format, int dots)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode("20000000001|01|F001|1|", QRCodeGenerator.ECCLevel.Q, forceUtf8: true);

        using var document = PdfDocument.Open(Render(format, TestData.Content()));
        var image = document.GetPage(1).GetImages().Should().ContainSingle().Subject;

        image.WidthInSamples.Should().Be(data.ModuleMatrix.Count * dots);
        image.BoundingBox.Width.Should().BeApproximately(data.ModuleMatrix.Count * dots * Dot, 0.1);
        image.BoundingBox.Height.Should().BeApproximately(image.BoundingBox.Width, 0.1);
        (image.BoundingBox.Left / Dot).Should().BeApproximately(Math.Round(image.BoundingBox.Left / Dot), 0.05);
    }

    [Theory]
    [InlineData(null, PdfFormat.A4)]
    [InlineData("a4", PdfFormat.A4)]
    [InlineData("A4", PdfFormat.A4)]
    [InlineData("ticket80", PdfFormat.Ticket80)]
    [InlineData("ticket58", PdfFormat.Ticket58)]
    public void Parse_KnownFormat_ReturnsIt(string? value, PdfFormat expected) => PdfFormats.Parse(value).Should().Be(expected);

    [Theory]
    [InlineData("a5")]
    [InlineData("ticket")]
    [InlineData("1")]
    [InlineData(" a4")]
    public void Parse_UnknownFormat_ReturnsNull(string value) => PdfFormats.Parse(value).Should().BeNull();

    [Theory]
    [InlineData("https://e-factura.sunat.gob.pe/ol-ti-itcpfegem/billService", true)]
    [InlineData("https://e-beta.sunat.gob.pe/ol-ti-itcpfegem-beta/billService", false)]
    [InlineData("https://e-factura.sunat.gob.pe.example.com/billService", false)]
    public void IsProductionEndpoint_OnlyTheSunatProductionHost(string url, bool expected) =>
        new SunatOptions { BillServiceUrl = url }.IsProductionEndpoint.Should().Be(expected);

    // Documents stored before the branch existed must keep the same hash, or their retries would conflict
    [Fact]
    public void Serialize_RequestWithoutBranch_LeavesThePropertyOut()
    {
        Json.Serialize(new IssueInvoiceCommand()).Should().NotContain("branch");
        Json.Serialize(new IssueCreditNoteCommand()).Should().NotContain("branch");
    }

    [Theory]
    [InlineData("", null, "Document.Branch.Name.Invalid")]
    [InlineData("A\nB", null, "Document.Branch.Name.Invalid")]
    [InlineData("SEDE", "A\tB", "Document.Branch.Address.Invalid")]
    public void Validate_BadBranch_IsRejected(string name, string? address, string code) =>
        new BranchRequestValidator().Validate(new BranchRequest(name, address)).Errors.Select(e => e.ErrorCode).Should().Contain(code);

    [Fact]
    public void Deserialize_ContentStoredWithoutBranch_StillPrints()
    {
        var stored = Json.Serialize(TestData.Content()).Replace(",\"branch\":null", string.Empty);

        var content = Json.Deserialize<DocumentContent>(stored);

        stored.Should().NotContain("branch");
        Text(Render(PdfFormat.A4, content)).Should().Contain("Establecimiento: 0000");
    }
}
