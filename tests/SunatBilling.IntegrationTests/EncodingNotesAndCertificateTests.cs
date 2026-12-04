using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using SunatBilling.IntegrationTests.Support;
using UglyToad.PdfPig;

namespace SunatBilling.IntegrationTests;

[Collection(ApiCollection.Name)]
public class EncodingNotesAndCertificateTests(ApiFixture api)
{
    // Accents, eñe, degree, typographic quotes and dash, then symbols outside Latin-1
    private const string Hard = "Devolución añejo 5° “doble” ‘simple’ – € Π Ω ≤";

    private static readonly UTF8Encoding Strict = new(false, true);

    private static string Words(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join(' ', document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    private static string InstallmentDate(int days) =>
        DateTime.UtcNow.AddHours(-5).AddDays(days).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static JsonObject Credit(string externalId, decimal price)
    {
        var invoice = TestTenant.Invoice(externalId, price: price);
        invoice["paymentTerms"] = Terms((price, 30));
        return invoice;
    }

    private static JsonObject Terms(params (decimal Amount, int Days)[] installments) => new()
    {
        ["type"] = "credit",
        ["installments"] = new JsonArray(installments
            .Select(i => (JsonNode)new JsonObject { ["amount"] = i.Amount, ["dueDate"] = InstallmentDate(i.Days) }).ToArray())
    };

    private static JsonObject Correction(string externalId, JsonNode affected, params (decimal Amount, int Days)[] installments)
    {
        var note = TestTenant.Note(externalId, affected, 1m, reasonCode: "13");
        note.Remove("lines");
        note.Remove("pricesIncludeIgv");
        note["paymentTerms"] = Terms(installments);
        return note;
    }

    [Fact]
    public async Task Post_HardCharacters_ReachTheSignedXmlTheZipAndThePdfUnchanged()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = TestTenant.Invoice("sale-1");
        invoice["customer"]!["name"] = Hard;
        invoice["lines"]![0]!["description"] = Hard;

        var (_, document) = await tenant.InvoiceAsync(invoice);
        var id = (string)document["id"]!;
        var response = await tenant.Client.GetAsync($"/api/v1/documents/{id}/xml");
        var xml = await response.Content.ReadAsByteArrayAsync();

        response.Content.Headers.ContentType!.ToString().Should().Be("application/xml; charset=utf-8");
        Strict.GetString(xml).Should().StartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>").And.Contain(Hard);
        var sent = api.Sunat.CallsOf(tenant.Ruc, "sendBill").Single();
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(sent.Zip!));
        var entry = archive.Entries.Single();
        using var content = new MemoryStream();
        await entry.Open().CopyToAsync(content);
        content.ToArray().Should().Equal(xml);
        entry.FullName.Should().Be($"{tenant.Ruc}-01-F001-1.xml");
        Words(await tenant.Client.GetByteArrayAsync($"/api/v1/documents/{id}/pdf")).Should().Contain(Hard);
    }

    [Fact]
    public async Task Post_BytesThatAreNotUtf8_AreRefusedWithoutConsumingANumber()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = TestTenant.Invoice("sale-1");
        invoice["lines"]![0]!["description"] = "DevoluciXn";
        var bytes = Encoding.UTF8.GetBytes(invoice.ToJsonString());
        bytes[Array.IndexOf(bytes, (byte)'X')] = 0xF3;
        var body = new ByteArrayContent(bytes);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };

        var response = await tenant.Client.PostAsync("/api/v1/documents/invoices", body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        invoice["lines"]![0]!["description"] = "Devoluci" + (char)0xFFFD + "n";
        (await tenant.InvoiceAsync(invoice)).Status.Should().Be(400);
        (await api.QueryAsync<int>("SELECT COUNT(*) FROM dbo.Series WHERE TenantId = @Id", new { tenant.Id })).Should().Equal(0);
    }

    [Fact]
    public async Task Get_Identifier_IsTheSameInTheResponseTheFilesTheQrAndThePdf()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, invoice) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", number: 7));
        var id = (string)invoice["id"]!;

        var xml = await tenant.Client.GetAsync($"/api/v1/documents/{id}/xml");
        var pdf = await tenant.Client.GetAsync($"/api/v1/documents/{id}/pdf");

        ((string)invoice["fullNumber"]!).Should().Be("F001-7");
        ((string)invoice["qrContent"]!).Should().Contain("|01|F001|7|");
        xml.Content.Headers.ContentDisposition!.FileName.Should().Be($"{tenant.Ruc}-01-F001-7.xml");
        pdf.Content.Headers.ContentDisposition!.FileName.Should().Be($"{tenant.Ruc}-01-F001-7.pdf");
        XDocument.Load(await xml.Content.ReadAsStreamAsync()).Root!.Elements().Single(e => e.Name.LocalName == "ID").Value.Should().Be("F001-7");
        Words(await pdf.Content.ReadAsByteArrayAsync()).Should().Contain("F001-7").And.NotContain("F001-0");
    }

    [Fact]
    public async Task CreditNote_Reason13_CarriesTheInstallmentsAndAZeroTotal()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, invoice) = await tenant.InvoiceAsync(Credit("sale-1", 100m));
        var request = Correction("nc13-1", invoice, (40m, 15), (60m, 45));

        var (status, note) = await tenant.CreditNoteAsync(request);

        status.Should().Be(201, note.ToJsonString());
        ((decimal)note["totals"]!["totalAmount"]!).Should().Be(0m);
        var xml = XDocument.Load(new MemoryStream(await tenant.Client.GetByteArrayAsync($"/api/v1/documents/{(string)note["id"]!}/xml")));
        xml.Descendants().Where(e => e.Name.LocalName == "PaymentMeansID").Select(e => e.Value).Should().Equal("Credito", "Cuota001", "Cuota002");
        xml.Descendants().Single(e => e.Name.LocalName == "PayableAmount").Value.Should().Be("0.00");
        (await tenant.CreditNoteAsync(request)).Status.Should().Be(200);
    }

    [Fact]
    public async Task CreditNote_Reason13AgainstWhatSunatWouldReject_CreatesNothing()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, cash) = await tenant.InvoiceAsync(TestTenant.Invoice("cash-1", price: 100m));
        var (_, credit) = await tenant.InvoiceAsync(Credit("credit-1", 100m));

        var (Status, Body) = await tenant.CreditNoteAsync(Correction("a", cash, (10m, 15)));
        var tooMuch = await tenant.CreditNoteAsync(Correction("b", credit, (60m, 15), (60m, 45)));
        var notDue = await tenant.CreditNoteAsync(Correction("c", credit, (10m, 0)));

        Status.Should().Be(422);
        ((string)Body["code"]!).Should().Be("Document.Affected.NotOnCredit");
        tooMuch.Status.Should().Be(400);
        notDue.Status.Should().Be(400);
        (await api.QueryAsync<int>("SELECT COUNT(*) FROM dbo.Documents WHERE TenantId = @Id", new { tenant.Id })).Should().Equal(2);
    }

    [Fact]
    public async Task Post_TextOrAmountsSunatWouldRefuse_AnswerBadRequestWithoutConsumingANumber()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var broken = TestTenant.Invoice("sale-1");
        broken["customer"]!["name"] = "CLIENTE" + Environment.NewLine + "PARTIDO";
        var shortName = TestTenant.Invoice("sale-2");
        shortName["customer"]!["name"] = "A";
        var huge = Credit("sale-3", 100m);
        huge["paymentTerms"] = Terms((decimal.MaxValue, 30), (decimal.MaxValue, 60));

        foreach (var request in new[] { broken, shortName, huge })
        {
            var (status, body) = await tenant.InvoiceAsync(request);
            status.Should().Be(400, body.ToJsonString());
        }

        (await api.QueryAsync<int>("SELECT COUNT(*) FROM dbo.Series WHERE TenantId = @Id", new { tenant.Id })).Should().Equal(0);
    }

    [Fact]
    public async Task CreditNote_Reason13WithPricesIncludeIgv_IsRefused()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, invoice) = await tenant.InvoiceAsync(Credit("sale-1", 100m));
        var request = Correction("nc13-1", invoice, (40m, 15));
        request["pricesIncludeIgv"] = true;

        var (status, body) = await tenant.CreditNoteAsync(request);

        status.Should().Be(400);
        body.ToJsonString().Should().Contain("Document.PricesIncludeIgv.NotAllowed");
    }

    [Fact]
    public async Task GetCertificate_EachTenant_SeesOnlyItsOwnExpiry()
    {
        var first = await TestTenant.CreateAsync(api);
        var second = await TestTenant.CreateAsync(api);
        var replaced = await second.Client.PutAsJsonAsync(
            "/api/v1/tenants/me/certificate", new { pfxBase64 = TestTenant.Pfx(second.Ruc, "p", toDays: 200), password = "p" });
        replaced.IsSuccessStatusCode.Should().BeTrue();

        var (_, a) = await first.GetAsync("/api/v1/tenants/me/certificate");
        var (_, b) = await second.GetAsync("/api/v1/tenants/me/certificate");

        ((int)a["daysRemaining"]!).Should().Be(29);
        ((int)b["daysRemaining"]!).Should().Be(199);
        ((bool)a["isValid"]!).Should().BeTrue();
        ((string)a["thumbprint"]!).Should().NotBe((string)b["thumbprint"]!);
        ((string)a["notAfter"]!).Should().EndWith("Z");
        (await api.Client().GetAsync("/api/v1/tenants/me/certificate")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Certificate_ExpiredOnUpdateOrAtSigningTime_IsRefused()
    {
        var tenant = await TestTenant.CreateAsync(api);

        var (Status, Body) = await TestTenant.Read(await tenant.Client.PutAsJsonAsync(
            "/api/v1/tenants/me/certificate", new { pfxBase64 = TestTenant.Pfx(tenant.Ruc, "p", fromDays: -30, toDays: -1), password = "p" }));
        await api.ExecuteAsync("UPDATE dbo.TenantCertificates SET NotAfter = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE TenantId = @Id", new { tenant.Id });
        var issued = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var (_, shown) = await tenant.GetAsync("/api/v1/tenants/me/certificate");

        Status.Should().Be(400);
        ((string)Body["code"]!).Should().Be("Tenant.Certificate.Expired");
        issued.Status.Should().Be(422);
        ((string)issued.Body["code"]!).Should().Be("Tenant.Certificate.Unusable");
        ((bool)shown["isValid"]!).Should().BeFalse();
        api.Sunat.CallsOf(tenant.Ruc).Should().BeEmpty();
    }
}
