using System.Net.Http.Json;
using System.Text.Json.Nodes;
using SunatBilling.IntegrationTests.Support;

namespace SunatBilling.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class LifecycleGuardTests(ApiFixture api)
{
    private const string Rotate = "/api/v1/tenants/me/api-keys/rotate";

    [Fact]
    public async Task Rotate_KeyAlreadyInOverlap_IsRefusedWhileTheNewKeyStillCan()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (Status, Body) = await tenant.PostAsync(Rotate, new { });

        var again = await tenant.PostAsync(Rotate, new { });

        Status.Should().Be(200);
        again.Status.Should().Be(409);
        Code(again.Body).Should().Be("Auth.ApiKey.AlreadyRotated");
        (await api.QueryAsync<int>("SELECT COUNT(*) FROM dbo.ApiKeys WHERE TenantId = @Id", new { tenant.Id })).Single().Should().Be(2);
        var newer = api.Client();
        newer.DefaultRequestHeaders.Add("X-Api-Key", (string)Body["apiKey"]!);
        (await newer.PostAsync(Rotate, null)).IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task Rotate_SameKeyAtOnce_CreatesOnlyOneNewKey()
    {
        var tenant = await TestTenant.CreateAsync(api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => tenant.PostAsync(Rotate, new { })));

        responses.Count(r => r.Status == 200).Should().Be(1);
        (await api.QueryAsync<int>("SELECT COUNT(*) FROM dbo.ApiKeys WHERE TenantId = @Id", new { tenant.Id })).Single().Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Void_InvoiceWithANoteStoppedByAnError_TheNoteCanNeverBeSentAfterwards(bool voidStillPending)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (Status, Body) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        var note = TestTenant.Note("nc-1", Body, 10m);
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Fault("0102"));
        var stopped = await tenant.CreditNoteAsync(note.DeepClone());
        ((string)stopped.Body["status"]!).Should().Be("Error");
        api.Sunat.Reset(tenant.Ruc);

        var voided = await tenant.PostAsync("/api/v1/documents/voided", new
        {
            externalId = "void-1",
            documents = new[] { new { documentId = (string)Body["id"]!, reason = "ANULACION DE PRUEBA" } }
        });
        voided.Status.Should().BeOneOf(200, 201, 202);
        if (!voidStillPending)
        {
            await api.DrainQueueAsync(tenant.Id);
        }

        var sentBefore = api.Sunat.CallsOf(tenant.Ruc, "sendBill").Count;
        var resent = await tenant.CreditNoteAsync(note.DeepClone());
        var credentials = await tenant.Client.PutAsJsonAsync("/api/v1/tenants/me/credentials", new { user = "MODDATOS", password = "otra-clave" });

        resent.Status.Should().Be(409);
        Code(resent.Body).Should().Be("Document.Affected.NotAccepted");
        credentials.IsSuccessStatusCode.Should().BeTrue();
        await api.DrainQueueAsync(tenant.Id);
        api.Sunat.CallsOf(tenant.Ruc, "sendBill").Count.Should().Be(sentBefore);
        var after = await tenant.GetAsync($"/api/v1/documents/{(string)stopped.Body["id"]!}");
        ((string)after.Body["status"]!).Should().Be("Error");
    }

    [Fact]
    public async Task Post_AfterTheLastNumberOfTheSeries_IsABusinessErrorInsteadOfAServerError()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var (status, _) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-last", number: 99_999_999));

        var (nextStatus, nextBody) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-next"));

        status.Should().Be(201);
        nextStatus.Should().Be(422);
        Code(nextBody).Should().Be("Document.Series.Exhausted");
        (await tenant.InvoiceAsync(TestTenant.Invoice("sale-own", number: 5))).Status.Should().Be(201);
        (await tenant.InvoiceAsync(TestTenant.Invoice("sale-other", "F002"))).Status.Should().Be(201);
    }

    private static string? Code(JsonNode body) => (string?)body["code"] ?? (string?)body["error"]?["code"];
}
