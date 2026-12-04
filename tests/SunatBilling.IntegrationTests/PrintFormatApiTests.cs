using System.Net;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Documents;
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

    private static JsonObject Annex(string? code = "0001") => new()
    {
        ["name"] = "Sucursal Miraflores",
        ["address"] = "AV. LARCO 500, MIRAFLORES",
        ["establishmentCode"] = code
    };

    private static async Task<string> AddressTypeCodeAsync(TestTenant tenant, JsonNode document)
    {
        var xml = XDocument.Parse(await tenant.Client.GetStringAsync($"/api/v1/documents/{(string)document["id"]!}/xml"));
        return xml.Descendants().Single(e => e.Name.LocalName == "AddressTypeCode").Value;
    }

    private static async Task AssertEstablishmentAsync(TestTenant tenant, JsonNode document, string code)
    {
        (await AddressTypeCodeAsync(tenant, document)).Should().Be(code);
        foreach (var format in new[] { "a4", "ticket80", "ticket58" })
        {
            var pdf = await tenant.Client.GetByteArrayAsync($"/api/v1/documents/{(string)document["id"]!}/pdf?format={format}");

            Read(pdf).Text.Replace(" ", string.Empty).Should().Contain($"(establecimiento{code})", format);
        }
    }

    [Theory]
    [InlineData("01", "F001")]
    [InlineData("03", "B001")]
    public async Task Post_WithAnnexBranch_PutsItsCodeInTheXmlAndThePdfOfTheDocumentAndItsNotes(string type, string series)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var request = TestTenant.Invoice("sale-1", series, type);
        request["branch"] = Annex();

        var (status, document) = await tenant.InvoiceAsync(request);
        var (_, credit) = await tenant.CreditNoteAsync(TestTenant.Note("note-1", document, 5m, series));
        var (_, debit) = await tenant.PostAsync("/api/v1/documents/debit-notes", TestTenant.Note("note-2", document, 1m, series));

        status.Should().Be(201, document.ToJsonString());
        foreach (var issued in new[] { document, credit, debit })
        {
            await AssertEstablishmentAsync(tenant, issued, "0001");
        }

        // The same request replays, another code under the same externalId is different content
        (await tenant.InvoiceAsync(request)).Status.Should().Be(200);
        request["branch"] = Annex("0002");
        var (conflict, problem) = await tenant.InvoiceAsync(request);
        conflict.Should().Be(409, problem.ToJsonString());
        ((string)problem["code"]!).Should().Be("Document.ExternalId.Conflict");
    }

    [Fact]
    public async Task Post_NoteWithItsOwnBranch_UsesItsCodeAndWithoutCodeKeepsTheAffectedOne()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var request = TestTenant.Invoice("sale-1");
        request["branch"] = Annex();
        var (_, invoice) = await tenant.InvoiceAsync(request);
        var other = TestTenant.Note("note-1", invoice, 1m);
        other["branch"] = new JsonObject { ["name"] = "Surco", ["address"] = "AV. BENAVIDES 1", ["establishmentCode"] = "0002" };
        var uncoded = TestTenant.Note("note-2", invoice, 1m);
        uncoded["branch"] = new JsonObject { ["name"] = "Mostrador 2" };

        var (_, first) = await tenant.CreditNoteAsync(other);
        var (_, second) = await tenant.CreditNoteAsync(uncoded);

        await AssertEstablishmentAsync(tenant, first, "0002");
        await AssertEstablishmentAsync(tenant, second, "0001");
        (await tenant.CreditNoteAsync(other)).Status.Should().Be(200);
    }

    [Fact]
    public async Task Post_BranchDeclaredAsFiscalWithAnotherAddress_IsRefusedOnInvoicesAndNotes()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, invoice) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var request = TestTenant.Invoice("sale-2");
        request["branch"] = Annex("0000");
        var note = TestTenant.Note("note-1", invoice, 1m);
        note["branch"] = Annex("0000");

        var results = new[] { await tenant.InvoiceAsync(request), await tenant.CreditNoteAsync(note) };

        foreach (var (status, problem) in results)
        {
            status.Should().Be(400, problem.ToJsonString());
            ((string)problem["code"]!).Should().Be("Document.Branch.EstablishmentCode.NotFiscalAddress");
        }

        request["branch"] = new JsonObject { ["name"] = "Principal", ["address"] = "Av. de Prueba 123, Lima", ["establishmentCode"] = "0000" };
        var (accepted, issued) = await tenant.InvoiceAsync(request);
        accepted.Should().Be(201, issued.ToJsonString());
        await AssertEstablishmentAsync(tenant, issued, "0000");
    }

    [Fact]
    public async Task Post_BranchWithoutCode_KeepsTheEstablishmentOfTheTenant()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var request = TestTenant.Invoice("sale-1");
        request["branch"] = new JsonObject { ["name"] = "Miraflores", ["address"] = "AV. LARCO 500" };

        var (status, invoice) = await tenant.InvoiceAsync(request);

        status.Should().Be(201, invoice.ToJsonString());
        await AssertEstablishmentAsync(tenant, invoice, "0000");
        AssertWarned(invoice);
        var (replayStatus, replay) = await tenant.InvoiceAsync(request);
        replayStatus.Should().Be(200);
        AssertWarned(replay);
        ((JsonArray)replay["sunat"]!["notes"]!).ToJsonString().Should().NotContain("Document.Branch");
        var (_, stored) = await tenant.GetAsync($"/api/v1/documents/{(string)invoice["id"]!}");
        stored["warnings"].Should().BeNull();
        api.Logs.Where(l => l.Contains((string)invoice["id"]!, StringComparison.Ordinal) && l.Contains("EstablishmentCode.Missing", StringComparison.Ordinal))
            .Should().NotBeEmpty().And.OnlyContain(l => !l.Contains("LARCO", StringComparison.Ordinal));
    }

    private static void AssertWarned(JsonNode body)
    {
        var warning = body["warnings"]!.AsArray().Single()!;
        ((string)warning["code"]!).Should().Be("Document.Branch.EstablishmentCode.Missing");
        ((string)warning["message"]!).Should().Contain("envía branch.establishmentCode");
    }

    [Fact]
    public async Task Post_NoteWithItsOwnUncodedAddressOnTheFiscalCode_IsWarned()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (_, invoice) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var note = TestTenant.Note("note-1", invoice, 1m);
        note["branch"] = new JsonObject { ["name"] = "Surco", ["address"] = "AV. BENAVIDES 1" };

        var (status, issued) = await tenant.CreditNoteAsync(note);

        invoice["warnings"].Should().BeNull();
        status.Should().Be(201, issued.ToJsonString());
        AssertWarned(issued);
        AssertWarned((await tenant.CreditNoteAsync(note)).Body);
    }

    [Fact]
    public async Task Post_NoteWithAnotherAddressAndNoCode_OfAnAnnexDocument_IsRefused()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var request = TestTenant.Invoice("sale-1");
        request["branch"] = Annex();
        var (_, invoice) = await tenant.InvoiceAsync(request);
        var other = TestTenant.Note("note-1", invoice, 1m);
        other["branch"] = new JsonObject { ["name"] = "Surco", ["address"] = "AV. BENAVIDES 1" };
        var same = TestTenant.Note("note-2", invoice, 1m);
        same["branch"] = new JsonObject { ["name"] = "Miraflores", ["address"] = "Av. Larco 500 - Miraflores" };

        var (refused, problem) = await tenant.CreditNoteAsync(other);
        var (accepted, issued) = await tenant.CreditNoteAsync(same);

        refused.Should().Be(400, problem.ToJsonString());
        ((string)problem["code"]!).Should().Be("Document.Branch.EstablishmentCode.Required");
        accepted.Should().Be(201, issued.ToJsonString());
        await AssertEstablishmentAsync(tenant, issued, "0001");
    }

    [Fact]
    public async Task Post_TopLevelFiscalCodeWithAnotherAddress_IsRefusedButAnOlderDocumentStillReplays()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var request = TestTenant.Invoice("sale-1");
        request["establishmentCode"] = "0000";
        request["branch"] = new JsonObject { ["name"] = "Miraflores", ["address"] = "AV. LARCO 500" };

        var (status, problem) = await tenant.InvoiceAsync(request);

        status.Should().Be(400, problem.ToJsonString());
        ((string)problem["code"]!).Should().Be("Document.Branch.EstablishmentCode.NotFiscalAddress");

        // A document stored before the rule is simulated by giving an issued one the hash of this request
        await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var hash = Hashing.OfRequest(Json.Deserialize<IssueInvoiceCommand>(request.ToJsonString()));
        await api.ExecuteAsync("UPDATE dbo.Documents SET RequestHash = @hash WHERE TenantId = @Id", new { hash, tenant.Id });
        (await tenant.InvoiceAsync(request)).Status.Should().Be(200);
    }

    // The refused body is stored on a rejected document and a corrected request with the same externalId follows it
    [Theory]
    [InlineData("UPDATE dbo.Documents SET Status = 'Rejected' WHERE Id = @id")]
    [InlineData("UPDATE dbo.Documents SET Status = 'Error', ErrorCategory = 'Content', HasUnknownOutcome = 0 WHERE Id = @id")]
    public async Task Post_RefusedBodyOfASupersededDocument_NeverIssuesNorRebuilds(string leaveCorrected)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var refused = TestTenant.Invoice("sale-1");
        refused["establishmentCode"] = "0000";
        refused["branch"] = new JsonObject { ["name"] = "Miraflores", ["address"] = "AV. LARCO 500" };
        var (_, first) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var hash = Hashing.OfRequest(Json.Deserialize<IssueInvoiceCommand>(refused.ToJsonString()));
        await api.ExecuteAsync(
            "UPDATE dbo.Documents SET Status = 'Rejected', RequestHash = @hash WHERE Id = @id",
            new { hash, id = Guid.Parse((string)first["id"]!) });
        var corrected = TestTenant.Invoice("sale-1");
        corrected["branch"] = Annex();
        var (created, second) = await tenant.InvoiceAsync(corrected);
        created.Should().Be(201, second.ToJsonString());
        await api.ExecuteAsync(leaveCorrected, new { id = Guid.Parse((string)second["id"]!) });

        var (status, problem) = await tenant.InvoiceAsync(refused);

        status.Should().Be(400, problem.ToJsonString());
        ((string)problem["code"]!).Should().Be("Document.Branch.EstablishmentCode.NotFiscalAddress");
        (await api.QueryAsync<int>("SELECT COUNT(*) FROM dbo.Documents WHERE TenantId = @Id", new { tenant.Id })).Single().Should().Be(2);
        (await AddressTypeCodeAsync(tenant, second)).Should().Be("0001");
    }

    [Fact]
    public async Task Post_TwoDifferentEstablishmentCodes_IsRefused()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var request = TestTenant.Invoice("sale-1");
        request["establishmentCode"] = "0002";
        request["branch"] = Annex();

        var (status, problem) = await tenant.InvoiceAsync(request);

        status.Should().Be(400);
        problem.ToJsonString().Should().Contain("Document.Branch.EstablishmentCode.Mismatch");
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
