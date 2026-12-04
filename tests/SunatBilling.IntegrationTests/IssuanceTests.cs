using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SunatBilling.IntegrationTests.Support;

namespace SunatBilling.IntegrationTests;

[Collection(ApiCollection.Name)]
public class IssuanceTests(ApiFixture api)
{
    private static string Status(JsonNode body) => (string)body["status"]!;

    private static string? Code(JsonNode body) => (string?)body["code"];

    [Fact]
    public async Task Post_SameExternalIdInParallel_IssuesOneDocumentAndSendsItOnce()
    {
        var tenant = await TestTenant.CreateAsync(api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => tenant.InvoiceAsync(TestTenant.Invoice("sale-1"))));

        responses.Select(r => r.Status).Should().OnlyContain(s => s == 200 || s == 201);
        responses.Count(r => r.Status == 201).Should().Be(1);
        responses.Select(r => (string)r.Body["id"]!).Distinct().Should().ContainSingle();
        api.Sunat.CallsOf(tenant.Ruc, "sendBill").Should().ContainSingle();
        (await api.QueryAsync<int>("SELECT LastNumber FROM dbo.Series WHERE TenantId = @Id", new { tenant.Id })).Should().Equal(1);
    }

    [Fact]
    public async Task Post_ManySalesInParallelOnNewSeries_NumbersAreConsecutiveWithoutDuplicatesOrErrors()
    {
        var tenant = await TestTenant.CreateAsync(api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 80)
            .Select(i => tenant.InvoiceAsync(TestTenant.Invoice($"sale-{i}", $"F{i % 8:000}"))));

        responses.Where(r => r.Status != 201).Select(r => r.Body.ToJsonString()).Should().BeEmpty();
        foreach (var series in responses.GroupBy(r => (string)r.Body["series"]!))
        {
            series.Select(r => (int)r.Body["number"]!).Order().Should().Equal(Enumerable.Range(1, 10), series.Key);
        }
    }

    [Fact]
    public async Task Post_ParallelRetriesMixedWithNewSales_LeaveNoGaps()
    {
        var tenant = await TestTenant.CreateAsync(api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 60).Select(i => tenant.InvoiceAsync(TestTenant.Invoice($"sale-{i % 12}"))));

        responses.Select(r => r.Status).Should().OnlyContain(s => s == 200 || s == 201);
        (await api.QueryAsync<int>("SELECT Number FROM dbo.Documents WHERE TenantId = @Id ORDER BY Number", new { tenant.Id }))
            .Should().Equal(Enumerable.Range(1, 12));
    }

    [Fact]
    public async Task Post_SameExternalIdWithOtherContent_Conflicts_AndDecimalScaleDoesNotCount()
    {
        var tenant = await TestTenant.CreateAsync(api);
        await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", price: 10.5m));

        var same = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", price: 10.500m, quantity: 1.00m));
        var other = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", price: 11m));

        same.Status.Should().Be(200);
        other.Status.Should().Be(409);
        Code(other.Body).Should().Be("Document.ExternalId.Conflict");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Post_RejectedBySunat_ConsumesTheNumberAndACorrectedSaleGetsANewOne(bool rejectedThroughCdr)
    {
        var tenant = await TestTenant.CreateAsync(api);
        api.Sunat.Script(tenant.Ruc, _ => rejectedThroughCdr ? FakeSunat.Bill("2335") : FakeSunat.Fault("2335", "alterado"));

        var rejected = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var repeated = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        api.Sunat.Reset(tenant.Ruc);
        var sameNumber = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", price: 12m, number: 1));
        var reissued = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", price: 12m));
        var reissuedAgain = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", price: 12m));
        var original = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));

        rejected.Status.Should().Be(201);
        Status(rejected.Body).Should().Be("Rejected");
        repeated.Status.Should().Be(200);
        ((string)repeated.Body["id"]!).Should().Be((string)rejected.Body["id"]!);
        sameNumber.Status.Should().Be(409);
        Code(sameNumber.Body).Should().Be("Document.Number.Duplicated");
        reissued.Status.Should().Be(201, reissued.Body.ToJsonString());
        Status(reissued.Body).Should().Be("Accepted");
        ((int)reissued.Body["number"]!).Should().Be(2);
        ((string)reissuedAgain.Body["id"]!).Should().Be((string)reissued.Body["id"]!);
        original.Status.Should().Be(409);
        api.Sunat.CallsOf(tenant.Ruc, "sendBill").Should().HaveCount(2);
    }

    [Fact]
    public async Task Post_SunatTimesOutAfterReceiving_NeverRenumbersAndEndsInReview()
    {
        var tenant = await TestTenant.CreateAsync(api);
        api.Sunat.ScriptAsync(tenant.Ruc, async call =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30));
            return FakeSunat.Default(call);
        });

        var first = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var retry = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var changed = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", price: 11m));
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Fault("1033", "El comprobante fue registrado previamente"));
        await api.DrainQueueAsync(tenant.Id);
        var final = await tenant.GetAsync($"/api/v1/documents/{(string)first.Body["id"]!}");

        first.Status.Should().Be(202);
        Status(first.Body).Should().Be("Pending");
        retry.Status.Should().Be(200);
        changed.Status.Should().Be(409);
        Status(final.Body).Should().Be("NeedsReview");
        ((string)final.Body["error"]!["code"]!).Should().Be("Sunat.Response.Unresolved");
        var sends = api.Sunat.CallsOf(tenant.Ruc, "sendBill");
        sends.Should().HaveCount(2);
        sends[1].Zip.Should().Equal(sends[0].Zip);
    }

    [Fact]
    public async Task Queue_CorruptCdr_KeepsTheDocumentPendingUntilAReadableOneArrives()
    {
        var tenant = await TestTenant.CreateAsync(api);
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Soap($"<applicationResponse>{Convert.ToBase64String([1, 2, 3])}</applicationResponse>"));

        var first = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Bill("0", "4252 - observacion"));
        await api.DrainQueueAsync(tenant.Id);
        var final = await tenant.GetAsync($"/api/v1/documents/{(string)first.Body["id"]!}");

        Status(first.Body).Should().Be("Pending");
        Status(final.Body).Should().Be("Accepted");
        final.Body["sunat"]!["notes"]!.AsArray().Select(n => (string)n!).Should().Equal("4252 - observacion");
    }

    [Fact]
    public async Task PutCredentials_AfterCredentialsError_RequeuesTheSameBytes()
    {
        var tenant = await TestTenant.CreateAsync(api);
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Fault("0102", "Usuario o contraseña incorrectos"));
        var failed = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        api.Sunat.Reset(tenant.Ruc);

        var update = await tenant.Client.PutAsync(
            "/api/v1/tenants/me/credentials", System.Net.Http.Json.JsonContent.Create(new { user = "MODDATOS", password = "nueva-clave" }));
        await api.DrainQueueAsync(tenant.Id);
        var final = await tenant.GetAsync($"/api/v1/documents/{(string)failed.Body["id"]!}");

        Status(failed.Body).Should().Be("Error");
        update.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Status(final.Body).Should().Be("Accepted");
        var sends = api.Sunat.CallsOf(tenant.Ruc, "sendBill");
        sends[1].Zip.Should().Equal(sends[0].Zip);
        sends[1].Password.Should().Be("nueva-clave");
    }

    [Theory]
    [InlineData("9999-12-31")]
    [InlineData("0001-01-01")]
    [InlineData("2999-01-01")]
    public async Task Post_ExtremeIssueDate_IsAValidationError(string date)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = TestTenant.Invoice("sale-1");
        invoice["issueDate"] = date;

        var response = await tenant.InvoiceAsync(invoice);

        response.Status.Should().Be(400, response.Body.ToJsonString());
    }

    [Theory]
    [InlineData("series", "\"F001\\n\"")]
    [InlineData("externalId", "null")]
    [InlineData("lines", /*lang=json,strict*/ "[{\"description\":\"A\\u0001\",\"quantity\":1,\"unitPrice\":1}]")]
    [InlineData("lines", /*lang=json,strict*/ "[{\"description\":\"A\\ud800\",\"quantity\":1,\"unitPrice\":1}]")]
    [InlineData("lines", /*lang=json,strict*/ "[{\"description\":\"A\",\"quantity\":999999999,\"unitPrice\":999999999}]")]
    [InlineData("lines", /*lang=json,strict*/ "[{\"description\":\"A\",\"quantity\":0.0000000001,\"unitPrice\":1}]")]
    [InlineData("lines", "[null]")]
    [InlineData("paymentTerms", /*lang=json,strict*/ "{\"type\":\"credit\",\"installments\":[null]}")]
    [InlineData("tenantId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("number", "100000000")]
    [InlineData("currency", "\"EUR\"")]
    public async Task Post_HostileInput_IsRejectedWithoutConsumingANumber(string property, string json)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = TestTenant.Invoice("sale-1");
        invoice.Remove(property);
        var text = invoice.ToJsonString().TrimEnd('}') + $",\"{property}\":{json}}}";

        var response = await tenant.Client.PostAsync("/api/v1/documents/invoices", new StringContent(text, Encoding.UTF8, "application/json"));
        var next = await tenant.InvoiceAsync(TestTenant.Invoice("sale-2"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        ((int)next.Body["number"]!).Should().Be(1);
    }

    [Theory]
    [InlineData("-", "00000000")]
    [InlineData("1", "00000000")]
    [InlineData("0", "00000000")]
    public async Task Post_LargeReceiptWithPlaceholderBuyer_RequiresIdentification(string type, string number)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var receipt = TestTenant.Invoice("sale-1", "B001", "03", 700.01m);
        receipt["customer"] = new JsonObject { ["documentType"] = type, ["documentNumber"] = number, ["name"] = "VARIOS" };

        var response = await tenant.InvoiceAsync(receipt);

        response.Status.Should().Be(400);
        Code(response.Body).Should().Be("Document.Customer.Required");
    }

    [Fact]
    public async Task CreditNote_FullAmountSentTwiceAtOnce_IssuesOneNoteAndReplaysTheOther()
    {
        var tenant = await TestTenant.CreateAsync(api);

        for (var round = 0; round < 8; round++)
        {
            var invoice = await tenant.InvoiceAsync(TestTenant.Invoice($"sale-{round}"));
            var note = TestTenant.Note($"nc-{round}", invoice.Body, 10m);

            var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => tenant.CreditNoteAsync(note.DeepClone())));

            responses.Where(r => r.Status is not (200 or 201)).Select(r => r.Body.ToJsonString()).Should().BeEmpty();
            responses.Select(r => (string)r.Body["id"]!).Distinct().Should().ContainSingle();
        }
    }

    [Fact]
    public async Task CreditNote_DifferentNotesAtOnce_NeverExceedTheInvoice()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));

        var responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(i => tenant.CreditNoteAsync(TestTenant.Note($"nc-{i}", invoice.Body, 4m))));

        responses.Count(r => r.Status == 201).Should().Be(2);
        responses.Where(r => r.Status != 201).Should().OnlyContain(r => r.Status == 422);
    }

    [Fact]
    public async Task CreditNote_StoppedByCredentials_KeepsItsAmountReserved()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Fault("0102"));
        var stopped = await tenant.CreditNoteAsync(TestTenant.Note("nc-1", invoice.Body, 10m));
        api.Sunat.Reset(tenant.Ruc);

        var second = await tenant.CreditNoteAsync(TestTenant.Note("nc-2", invoice.Body, 10m));

        Status(stopped.Body).Should().Be("Error");
        second.Status.Should().Be(422, second.Body.ToJsonString());
    }

    [Fact]
    public async Task CreditNote_CorrectedAfterAnError_CanNotExceedTheInvoice()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Fault("0151", "nombre incorrecto"));
        var stopped = await tenant.CreditNoteAsync(TestTenant.Note("nc-1", invoice.Body, 4m));
        api.Sunat.Reset(tenant.Ruc);

        var excessive = await tenant.CreditNoteAsync(TestTenant.Note("nc-1", invoice.Body, 500m));
        var corrected = await tenant.CreditNoteAsync(TestTenant.Note("nc-1", invoice.Body, 10m));

        Status(stopped.Body).Should().Be("Error");
        excessive.Status.Should().Be(422, excessive.Body.ToJsonString());
        corrected.Status.Should().Be(200, corrected.Body.ToJsonString());
        Status(corrected.Body).Should().Be("Accepted");
        ((int)corrected.Body["number"]!).Should().Be((int)stopped.Body["number"]!);
    }
}
