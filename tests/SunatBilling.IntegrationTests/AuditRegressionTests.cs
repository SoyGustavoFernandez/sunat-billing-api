using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SunatBilling.Application.Abstractions;
using SunatBilling.IntegrationTests.Support;

namespace SunatBilling.IntegrationTests;

[Collection(ApiCollection.Name)]
public class AuditRegressionTests(ApiFixture api)
{
    private static object Void(string externalId, string id) =>
        new { externalId, documents = new[] { new { documentId = id, reason = "ERROR DE PRUEBA" } } };

    [Fact]
    public async Task Void_SameExternalIdWithDifferentDocumentsAtOnce_CreatesOneBatch()
    {
        var tenant = await TestTenant.CreateAsync(api);

        for (var round = 0; round < 3; round++)
        {
            var ids = new List<string>();
            for (var i = 0; i < 6; i++)
            {
                ids.Add((string)(await tenant.InvoiceAsync(TestTenant.Invoice($"sale-{round}-{i}"))).Body["id"]!);
            }

            // Different casing is the same externalId for the database
            var responses = await Task.WhenAll(ids.Select(
                (id, i) => tenant.PostAsync("/api/v1/documents/voided", Void((i % 2 == 0 ? "void-" : "VOID-") + round, id))));

            responses.Count(r => r.Status == 202).Should().Be(1);
            responses.Where(r => r.Status != 202).Select(r => (string)r.Body["code"]!).Should().OnlyContain(c => c == "Void.ExternalId.Conflict");
            (await api.QueryAsync<int>(
                "SELECT COUNT(*) FROM dbo.VoidBatches WHERE TenantId = @Id AND ExternalId = @external",
                new { tenant.Id, external = $"void-{round}" })).Single().Should().Be(1);
        }
    }

    [Fact]
    public async Task Invoice_SameRequestInParallelAndRejected_ConsumesOneNumber()
    {
        var tenant = await TestTenant.CreateAsync(api);
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Fault("2335"));

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => tenant.InvoiceAsync(TestTenant.Invoice("sale-1"))));

        responses.Select(r => (string)r.Body["id"]!).Distinct().Should().ContainSingle();
        (await api.QueryAsync<int>("SELECT COUNT(*) FROM dbo.Documents WHERE TenantId = @Id", new { tenant.Id })).Single().Should().Be(1);
    }

    [Fact]
    public async Task Webhooks_TwentyFiveRegistrationsAtOnce_KeepFiveActive()
    {
        var tenant = await TestTenant.CreateAsync(api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 25).Select(i => tenant.PostAsync(
            "/api/v1/webhooks", new { url = $"https://example.com/p{i}", events = new[] { "void.rejected" } })));

        responses.Count(r => r.Status == 201).Should().Be(5);
        responses.Count(r => r.Status == 409).Should().Be(20);
        (await api.QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.WebhookEndpoints WHERE TenantId = @Id AND IsActive = 1", new { tenant.Id })).Single().Should().Be(5);
    }

    [Theory]
    [InlineData(260)]
    [InlineData(300)]
    public async Task Webhooks_HostTooLong_IsABadRequest(int length)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var host = string.Join('.', Enumerable.Repeat(new string('a', 50), (length / 50) + 1))[..length];

        var (status, body) = await tenant.PostAsync("/api/v1/webhooks", new { url = $"https://{host}/h", events = new[] { "void.rejected" } });

        status.Should().Be(400, body.ToJsonString());
        ((string)body["code"]!).Should().Be("Webhook.Url.NotAllowed");
    }

    private HttpClient Platform(HttpClient client)
    {
        client.DefaultRequestHeaders.Add("X-Platform-Key", api.PlatformKey);
        return client;
    }

    [Fact]
    public async Task Certificate_OfAnotherRuc_IsRefusedAtRegistrationAndReplacement()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var ruc = TestTenant.NewRuc();
        var foreign = TestTenant.Pfx(tenant.Ruc, "p");

        var (Status, Body) = await TestTenant.Read(
            await Platform(api.Client()).PostAsJsonAsync("/api/v1/tenants", TestTenant.Registration(ruc, "s", foreign, "p")));
        var replacement = await TestTenant.Read(await tenant.Client.PutAsJsonAsync(
            "/api/v1/tenants/me/certificate", new { pfxBase64 = TestTenant.Pfx(ruc, "p"), password = "p" }));

        Status.Should().Be(400);
        ((string)Body["code"]!).Should().Be("Tenant.Certificate.RucMismatch");
        replacement.Status.Should().Be(400);
        ((string)replacement.Body["code"]!).Should().Be("Tenant.Certificate.RucMismatch");
    }

    [Fact]
    public async Task Certificate_RucCheckDisabled_AcceptsAnotherSubject()
    {
        using var factory = api.Configure(builder => builder.UseSetting("Certificate:RequireRucMatch", "false"));
        var pfx = TestTenant.Pfx(TestTenant.NewRuc(), "p");

        var response = await Platform(factory.CreateClient()).PostAsJsonAsync(
            "/api/v1/tenants", TestTenant.Registration(TestTenant.NewRuc(), "s", pfx, "p"));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static JsonObject Receipt(string externalId, string currency, decimal price, decimal? rate)
    {
        var receipt = TestTenant.Invoice(externalId, "B001", "03", price);
        receipt["currency"] = currency;
        if (rate is not null)
        {
            receipt["exchangeRate"] = rate;
        }

        return receipt;
    }

    [Theory]
    [InlineData("USD", "10", null, "Document.Customer.Required")]
    [InlineData("USD", "200", "3.50", null)]
    [InlineData("USD", "200.01", "3.50", "Document.Customer.Required")]
    [InlineData("PEN", "700", null, null)]
    [InlineData("PEN", "700.01", null, "Document.Customer.Required")]
    [InlineData("PEN", "10", "3.50", "Request.Validation")]
    [InlineData("USD", "10", "0", "Request.Validation")]
    public async Task Receipt_Anonymous_AppliesTheLimitInSoles(string currency, string price, string? rate, string? code)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invariant = System.Globalization.CultureInfo.InvariantCulture;

        var (status, body) = await tenant.InvoiceAsync(Receipt(
            "sale-1", currency, decimal.Parse(price, invariant), rate is null ? null : decimal.Parse(rate, invariant)));

        status.Should().Be(code is null ? 201 : 400, body.ToJsonString());
        if (code is not null)
        {
            ((string)body["code"]!).Should().Be(code);
        }
    }

    [Theory]
    [InlineData("0", "-")]
    [InlineData("0", "0-0")]
    [InlineData("0", "00000000")]
    [InlineData("1", "00000000")]
    public async Task Receipt_NumberOfZerosAndDashesAboveTheLimit_NeedsTheBuyer(string documentType, string number)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var receipt = Receipt("sale-1", "PEN", 800m, null);
        receipt["customer"] = new JsonObject { ["documentType"] = documentType, ["documentNumber"] = number, ["name"] = "CLIENTES VARIOS" };

        var (status, body) = await tenant.InvoiceAsync(receipt);

        status.Should().Be(400, body.ToJsonString());
        ((string)body["code"]!).Should().BeOneOf("Document.Customer.Required", "Request.Validation");
    }

    [Theory]
    [InlineData("venta-\u00e9")]
    [InlineData("venta\u00a0")]
    [InlineData("venta\t1")]
    [InlineData("\uff56enta")]
    public async Task ExternalId_OutsidePrintableAscii_IsRefused(string externalId)
    {
        var tenant = await TestTenant.CreateAsync(api);
        var invoice = await tenant.InvoiceAsync(TestTenant.Invoice(externalId));
        var voided = await tenant.PostAsync("/api/v1/documents/voided", Void(externalId, Guid.NewGuid().ToString()));
        var note = await tenant.CreditNoteAsync(TestTenant.Note(
            externalId, new JsonObject { ["documentType"] = "01", ["series"] = "F001", ["number"] = 1 }, 1m));

        foreach (var (status, body) in new[] { invoice, voided, note })
        {
            status.Should().Be(400, body.ToJsonString());
            body.ToJsonString().Should().Contain("ExternalId.Invalid");
        }
    }

    [Fact]
    public async Task Logs_DuplicatedKeyAndInlineFailure_CarryNoMessagesNorValues()
    {
        var tenant = await TestTenant.CreateAsync(api);
        await tenant.InvoiceAsync(TestTenant.Invoice("sale-1", number: 7));
        var (Status, Body) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-2", number: 7));
        api.Sunat.Script(tenant.Ruc, _ => throw new InvalidOperationException("VALUE-THAT-MUST-NOT-BE-LOGGED"));
        await tenant.InvoiceAsync(TestTenant.Invoice("sale-3"));

        Status.Should().Be(409);
        var logs = string.Join('\n', api.Logs);
        logs.Should().Contain("InvalidOperationException");
        logs.Should().NotContain("VALUE-THAT-MUST-NOT-BE-LOGGED").And.NotContain("duplicate key").And.NotContain("Failed executing DbCommand");
    }

    [Fact]
    public async Task Describe_DuplicatedKey_NamesCodeAndConstraintOnly()
    {
        var tenant = await TestTenant.CreateAsync(api);
        await using var connection = new SqlConnection(api.ConnectionString);
        var insert = () => connection.ExecuteAsync(
            "INSERT INTO dbo.Tenants SELECT * FROM dbo.Tenants WHERE Id = @Id", new { tenant.Id });

        var error = (await insert.Should().ThrowAsync<SqlException>()).Which;
        var text = api.Services.GetRequiredService<IDatabaseErrorInspector>().Describe(new InvalidOperationException("secret", error));

        text.Should().StartWith("InvalidOperationException > SqlException(26").And.Contain("_Tenants");
        text.Should().NotContain("secret").And.NotContain(tenant.Ruc).And.NotContain(tenant.Id.ToString());
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("", "false", false)]
    [InlineData(null, "true", true)]
    [InlineData("10.0.0.0/8", null, true)]
    public void Startup_OutsideDevelopment_NeedsProxyNetworksOrAnExplicitNoProxy(string? network, string? noProxy, bool starts)
    {
        using var factory = api.Configure(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ForwardedHeaders:KnownNetworks:0", network);
            builder.UseSetting("ForwardedHeaders:NoProxy", noProxy);
        });

        var start = () => factory.CreateClient();

        if (starts)
        {
            start.Should().NotThrow();
        }
        else
        {
            start.Should().Throw<Exception>().Which.ToString().Should().Contain("ForwardedHeaders:KnownNetworks");
        }
    }

    private async Task<JsonNode> OpenApiAsync() => JsonNode.Parse(await api.Client().GetStringAsync("/swagger/v1/swagger.json"))!;

    private static IEnumerable<(string Method, string Path, JsonNode Operation)> Operations(JsonNode document) =>
        from path in document["paths"]!.AsObject()
        from operation in path.Value!.AsObject()
        select (operation.Key.ToUpperInvariant(), path.Key, operation.Value!);

    [Fact]
    public async Task OpenApi_Operations_DeclareTheirSecurityStatusCodesAndFormats()
    {
        var operations = Operations(await OpenApiAsync()).ToDictionary(o => $"{o.Method} {o.Path}", o => o.Operation);
        string Security(string key)
        {
            return operations[key]["security"] is JsonArray list
            ? string.Join(',', list.SelectMany(r => r!.AsObject().Select(s => s.Key)).Order())
            : string.Empty;
        }

        string Codes(string key)
        {
            return string.Join(',', operations[key]["responses"]!.AsObject().Select(r => r.Key).Order());
        }

        Security("GET /health/live").Should().BeEmpty();
        Security("GET /health/ready").Should().BeEmpty();
        Security("POST /api/v1/tenants").Should().Be("PlatformKey");
        Security("POST /api/v1/auth/token").Should().Be("ApiKey");
        Security("POST /api/v1/tenants/me/api-keys/rotate").Should().Be("ApiKey");
        Security("POST /api/v1/documents/invoices").Should().Be("ApiKey,Bearer");
        Codes("POST /api/v1/documents/invoices").Should().Be("200,201,202,400,401,409,413,422,429");
        Codes("POST /api/v1/documents/credit-notes").Should().Be("200,201,202,400,401,409,413,422,429");
        Codes("POST /api/v1/documents/voided").Should().Be("200,202,400,401,404,409,413,422,429");
        Codes("POST /api/v1/webhooks").Should().Be("201,400,401,409,413,429");
        Codes("PUT /api/v1/tenants/me/credentials").Should().Be("204,400,401,409,413,429");
        string Example(string key, string status)
        {
            return (string)operations[key]["responses"]![status]!["content"]!["application/problem+json"]!["example"]!["code"]!;
        }

        Example("POST /api/v1/tenants", "409").Should().Be("Tenant.Ruc.Duplicated");
        Example("POST /api/v1/tenants", "401").Should().Be("Auth.PlatformKey.Invalid");
        Example("PUT /api/v1/tenants/me/certificate", "409").Should().Be("Concurrency.Conflict");
        Example("GET /api/v1/tenants/me/certificate", "404").Should().Be("Tenant.Certificate.NotFound");
        Example("POST /api/v1/webhooks", "409").Should().Be("Webhook.Limit.Exceeded");
        Example("DELETE /api/v1/webhooks/{id}", "404").Should().Be("Webhook.NotFound");
        Example("GET /api/v1/documents/voided/{id}", "404").Should().Be("Void.NotFound");
        Example("POST /api/v1/documents/voided", "422").Should().Be("Void.Document.DeadlineExceeded");
        Example("POST /api/v1/documents/invoices", "422").Should().Be("Document.Series.Exhausted");
        Example("POST /api/v1/documents/credit-notes", "422").Should().Be("Document.Affected.NotFound");
        Codes("POST /api/v1/tenants").Should().Be("201,400,401,409,413,429");
        Codes("GET /api/v1/tenants/me/consultation-url").Should().Be("200,401,429");
        Codes("PUT /api/v1/tenants/me/consultation-url").Should().Be("200,400,401,413,429");
        Codes("DELETE /api/v1/tenants/me/consultation-url").Should().Be("204,401,429");
        Security("PUT /api/v1/tenants/me/consultation-url").Should().Be("ApiKey,Bearer");
        Codes("GET /api/v1/documents/{id}/cdr").Should().Be("200,401,404,429");
        Codes("GET /health/ready").Should().Be("200,503");
        var format = operations["GET /api/v1/documents/{id}/pdf"]["parameters"]!.AsArray().Single(p => (string)p!["name"]! == "format")!;
        format["schema"]!["enum"]!.AsArray().Select(v => (string)v!).Should().Equal("a4", "ticket80", "ticket58");
    }

    [Fact]
    public async Task OpenApi_RequestExamples_AreReadAndValidatedByTheApi()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var platform = Platform(api.Client());
        var withBody = Operations(await OpenApiAsync()).Where(o => o.Operation["requestBody"] is not null)
            .OrderBy(o => o.Path.EndsWith("invoices", StringComparison.Ordinal) ? 0 : 1).ToList();

        withBody.Should().HaveCount(9);
        foreach (var (method, path, operation) in withBody)
        {
            var example = operation["requestBody"]!["content"]!["application/json"]!["example"];
            example.Should().NotBeNull(path);
            var json = example!.ToJsonString().Replace("2026-12-04", TestTenant.Today, StringComparison.Ordinal);
            using var request = new HttpRequestMessage(new HttpMethod(method), path)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            var response = await (path == "/api/v1/tenants" ? platform : tenant.Client).SendAsync(request);

            var text = await response.Content.ReadAsStringAsync();
            text.Should().NotContain("Request.Invalid", path).And.NotContain("Request.Validation", path);
            ((int)response.StatusCode).Should().BeLessThan(500, path);
        }
    }
}
