using SunatBilling.IntegrationTests.Support;

namespace SunatBilling.IntegrationTests;

[Collection(ApiCollection.Name)]
public class VoidTests(ApiFixture api)
{
    private static object Request(string externalId, params string[] ids) =>
        new { externalId, documents = ids.Select(id => new { documentId = id, reason = "ERROR DE PRUEBA" }).ToArray() };

    private static async Task<string> IssueAsync(TestTenant tenant, string externalId, string type = "01") =>
        (string)(await tenant.InvoiceAsync(TestTenant.Invoice(externalId, type == "01" ? "F001" : "B001", type))).Body["id"]!;

    private static async Task<string> StatusOf(TestTenant tenant, string id) =>
        (string)(await tenant.GetAsync($"/api/v1/documents/{id}")).Body["status"]!;

    [Fact]
    public async Task Void_InvoiceAndReceipt_UsesRaAndRcAndEndsVoidedThroughTheTicket()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = await IssueAsync(tenant, "sale-1");
        var receipt = await IssueAsync(tenant, "sale-2", "03");

        var (Status, Body) = await tenant.PostAsync("/api/v1/documents/voided", Request("void-1", invoice, receipt));
        api.Sunat.Script(tenant.Ruc, call => call.Operation == "getStatus" ? FakeSunat.Status("98", null) : FakeSunat.Default(call));
        await api.DrainQueueAsync(tenant.Id);
        var processing = await StatusOf(tenant, invoice);
        api.Sunat.Reset(tenant.Ruc);
        await api.DrainQueueAsync(tenant.Id);

        Status.Should().Be(202, Body.ToJsonString());
        Body["batches"]!.AsArray().Select(b => (string)b!["kind"]!).Should().BeEquivalentTo("RA", "RC");
        processing.Should().Be("Voiding");
        (await StatusOf(tenant, invoice)).Should().Be("Voided");
        (await StatusOf(tenant, receipt)).Should().Be("Voided");
        api.Sunat.CallsOf(tenant.Ruc, "sendSummary").Should().HaveCount(2);
    }

    [Fact]
    public async Task Void_SameExternalIdInParallel_CreatesOneBatchAndReplaysTheRest()
    {
        var tenant = await TestTenant.CreateAsync(api);

        for (var round = 0; round < 3; round++)
        {
            var id = await IssueAsync(tenant, $"sale-{round}");

            var responses = await Task.WhenAll(Enumerable.Range(0, 10)
                .Select(_ => tenant.PostAsync("/api/v1/documents/voided", Request($"void-{round}", id))));

            responses.Where(r => r.Status is not (200 or 202)).Select(r => r.Body.ToJsonString()).Should().BeEmpty();
            responses.Select(r => (string)r.Body["batches"]![0]!["id"]!).Distinct().Should().ContainSingle();
        }
    }

    [Fact]
    public async Task Void_SameDocumentUnderDifferentExternalIdsAtOnce_OnlyOneWins()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var id = await IssueAsync(tenant, "sale-1");

        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(i => tenant.PostAsync("/api/v1/documents/voided", Request($"void-{i}", id))));

        responses.Count(r => r.Status == 202).Should().Be(1);
        responses.Where(r => r.Status != 202).Should().OnlyContain(r => r.Status == 409);
    }

    [Fact]
    public async Task Void_UnreadableCdrForTheTicket_RetriesAndEndsInReviewAfterTheLimit()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var id = await IssueAsync(tenant, "sale-1");
        var (Status, Body) = await tenant.PostAsync("/api/v1/documents/voided", Request("void-1", id));
        var batch = (string)Body["batches"]![0]!["id"]!;
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Status("0", [1, 2, 3]));

        await api.DrainQueueAsync(tenant.Id);
        var retrying = (await tenant.GetAsync($"/api/v1/documents/voided/{batch}")).Body;
        await api.ExecuteAsync("UPDATE dbo.VoidBatches SET TicketReceivedAt = DATEADD(HOUR, -73, SYSUTCDATETIME()) WHERE Id = @batch", new { batch });
        await api.DrainQueueAsync(tenant.Id);
        var final = (await tenant.GetAsync($"/api/v1/documents/voided/{batch}")).Body;

        ((string)retrying["status"]!).Should().Be("AwaitingTicket");
        ((string)final["status"]!).Should().Be("NeedsReview");
    }

    [Fact]
    public async Task Void_RejectedByTheTicket_ReturnsTheDocumentToAcceptedAndAllowsAnotherAttempt()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var id = await IssueAsync(tenant, "sale-1");
        await tenant.PostAsync("/api/v1/documents/voided", Request("void-1", id));
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Status("99", FakeSunat.Cdr("2335")));
        await api.DrainQueueAsync(tenant.Id);
        api.Sunat.Reset(tenant.Ruc);

        var status = await StatusOf(tenant, id);
        var (Status, Body) = await tenant.PostAsync("/api/v1/documents/voided", Request("void-1", id));

        status.Should().Be("Accepted");
        Status.Should().Be(202, Body.ToJsonString());
    }

    [Fact]
    public async Task Void_InvoiceWithALiveNoteOrNotAccepted_IsRefused()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (Status, Body) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        await tenant.CreditNoteAsync(TestTenant.Note("nc-1", Body, 1m));
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Fault("2335"));
        var rejected = await IssueAsync(tenant, "sale-2");

        var withNote = await tenant.PostAsync("/api/v1/documents/voided", Request("void-1", (string)Body["id"]!));
        var notAccepted = await tenant.PostAsync("/api/v1/documents/voided", Request("void-2", rejected));
        var unknown = await tenant.PostAsync("/api/v1/documents/voided", Request("void-3", Guid.NewGuid().ToString()));

        ((string)withNote.Body["code"]!).Should().Be("Void.Document.HasActiveNotes");
        ((string)notAccepted.Body["code"]!).Should().Be("Void.Document.NotAccepted");
        unknown.Status.Should().Be(404);
    }
}
