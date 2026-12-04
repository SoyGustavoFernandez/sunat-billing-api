using System.Net;
using System.Text.Json.Nodes;
using SunatBilling.IntegrationTests.Support;
using UglyToad.PdfPig;

namespace SunatBilling.IntegrationTests;

[Collection(ApiCollection.Name)]
public class PrintFormatApiTests(ApiFixture api)
{
    private static (int Pages, double Width, string Text) Read(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        var text = string.Join(' ', document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
        return (document.NumberOfPages, document.GetPage(1).Width, text);
    }

    [Theory]
    [InlineData("", 595.28)]
    [InlineData("?format=a4", 595.28)]
    [InlineData("?format=ticket80", 226.77)]
    [InlineData("?format=ticket58", 164.41)]
    public async Task Get_Pdf_ReturnsTheRequestedPaper(string query, double width)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, document) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));

        var response = await tenant.Client.GetAsync($"/api/v1/documents/{(string)document["id"]!}/pdf{query}");

        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.FileName.Should().Be($"{tenant.Ruc}-01-F001-1.pdf");
        var (_, Width, Text) = Read(await response.Content.ReadAsByteArrayAsync());
        Width.Should().BeApproximately(width, 0.5);
        Text.Should().Contain("F001-1").And.Contain("PRUEBAS");
    }

    [Fact]
    public async Task Get_PdfWithUnknownFormat_Answers400WithItsOwnCode()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, document) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));

        var response = await tenant.Client.GetAsync($"/api/v1/documents/{(string)document["id"]!}/pdf?format=a5");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        ((string)problem["code"]!).Should().Be("Document.Pdf.Format.Invalid");
    }

    [Fact]
    public async Task Post_WithBranch_PrintsItOnTheInvoiceAndItsNoteAndStaysIdempotent()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var request = TestTenant.Invoice("sale-1");
        request["establishmentCode"] = "0002";
        request["branch"] = new JsonObject { ["name"] = "Miraflores", ["address"] = "AV. LARCO 500" };

        var (status, invoice) = await tenant.InvoiceAsync(request);
        var (_, note) = await tenant.CreditNoteAsync(TestTenant.Note("note-1", invoice, 10m));

        status.Should().Be(201, invoice.ToJsonString());
        (await tenant.InvoiceAsync(request)).Status.Should().Be(200);
        foreach (var id in new[] { (string)invoice["id"]!, (string)note["id"]! })
        {
            var text = Read(await tenant.Client.GetByteArrayAsync($"/api/v1/documents/{id}/pdf?format=ticket80")).Text;
            text.Should().Contain("Sucursal: Miraflores (establecimiento 0002)").And.Contain("AV. LARCO 500");
        }
    }

    [Fact]
    public async Task Post_WithBadBranch_IsRefused()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var request = TestTenant.Invoice("sale-1");
        request["branch"] = new JsonObject { ["name"] = " " };

        var (status, problem) = await tenant.InvoiceAsync(request);

        status.Should().Be(400);
        problem.ToJsonString().Should().Contain("Document.Branch.Name.Invalid");
    }

    [Fact]
    public async Task Get_PdfOfARejectedDocument_IsMarkedInEveryFormat()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, document) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        await api.ExecuteAsync("UPDATE dbo.Documents SET Status = 'Rejected' WHERE TenantId = @Id", new { tenant.Id });

        foreach (var format in new[] { "a4", "ticket80", "ticket58" })
        {
            var pdf = await tenant.Client.GetByteArrayAsync($"/api/v1/documents/{(string)document["id"]!}/pdf?format={format}");

            Read(pdf).Text.Should().Contain("RECHAZADO");
        }
    }

    [Theory]
    [InlineData("Voiding", "ANULACIÓNENTRÁMITE-VIGENTEMIENTRASSUNATNOLAACEPTE", false)]
    [InlineData("Voided", "ANULADO-SINVALIDEZTRIBUTARIA", true)]
    [InlineData("Pending", "PENDIENTEDEVALIDACIÓN-AÚNSINCONSTANCIADESUNAT", false)]
    [InlineData("NeedsReview", "PENDIENTEDEVALIDACIÓN-AÚNSINCONSTANCIADESUNAT", false)]
    [InlineData("Error", "NOVALIDADOPORSUNAT-AÚNSINCONSTANCIADESUNAT", false)]
    public async Task Get_PdfByStatus_ClaimsOnlyWhatIsKnown(string status, string notice, bool invalid)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, document) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        await api.ExecuteAsync("UPDATE dbo.Documents SET Status = @status WHERE TenantId = @Id", new { status, tenant.Id });

        var pdf = await tenant.Client.GetByteArrayAsync($"/api/v1/documents/{(string)document["id"]!}/pdf?format=ticket58");

        var text = Read(pdf).Text.Replace(" ", string.Empty);
        text.Should().Contain(notice);
        text.Contains("SINVALIDEZ", StringComparison.Ordinal).Should().Be(invalid);
    }

    [Theory]
    [InlineData("a4")]
    [InlineData("ticket80")]
    [InlineData("ticket58")]
    public async Task Get_PdfOfAnExpiredDocument_IsDeclaredInvalid(string format)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, document) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        await api.ExecuteAsync("UPDATE dbo.Documents SET Status = 'Error', ErrorCategory = 'Expired' WHERE TenantId = @Id", new { tenant.Id });

        var pdf = await tenant.Client.GetByteArrayAsync($"/api/v1/documents/{(string)document["id"]!}/pdf?format={format}");

        var text = Read(pdf).Text.Replace(" ", string.Empty);
        text.Should().Contain("NOVALIDADOPORSUNAT-SINVALIDEZTRIBUTARIA").And.NotContain("SINCONSTANCIA");
    }

    [Fact]
    public async Task Get_Swagger_DocumentsTheFormatParameter()
    {
        var swagger = JsonNode.Parse(await api.Client().GetStringAsync("/swagger/v1/swagger.json"))!;

        var operation = swagger["paths"]!["/api/v1/documents/{id}/pdf"]!["get"]!;
        var format = operation["parameters"]!.AsArray().Single(p => (string)p!["name"]! == "format")!;
        ((string)format["in"]!).Should().Be("query");
        ((string)format["description"]!).Should().Contain("ticket80").And.Contain("ticket58").And.Contain("a4");
        operation["responses"]!.AsObject().Select(r => r.Key).Should().Contain("400").And.Contain("200");
    }
}
