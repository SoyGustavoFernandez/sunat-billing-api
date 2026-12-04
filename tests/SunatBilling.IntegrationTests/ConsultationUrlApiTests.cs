using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using SunatBilling.IntegrationTests.Support;
using UglyToad.PdfPig;

namespace SunatBilling.IntegrationTests;

[Collection(ApiCollection.Name)]
public class ConsultationUrlApiTests(ApiFixture api)
{
    private const string Route = "/api/v1/tenants/me/consultation-url";
    private const string Fallback = "notieneconsultaenlíneaconfigurada";
    private static readonly string[] Formats = ["a4", "ticket80", "ticket58"];

    private static async Task<string?> StoredAsync(HttpClient client) =>
        (string?)JsonNode.Parse(await client.GetStringAsync(Route))!["consultationUrl"];

    private static Task<HttpResponseMessage> SetAsync(HttpClient client, string? url) =>
        client.PutAsJsonAsync(Route, new { consultationUrl = url });

    private static async Task<string> IssueAsync(TestTenant tenant)
    {
        var (status, document) = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        status.Should().Be(201, document.ToJsonString());
        return (string)document["id"]!;
    }

    // Spaces are dropped because each paper width breaks the lines differently
    private static async Task<string> PdfTextAsync(HttpClient client, string id, string format)
    {
        using var document = PdfDocument.Open(await client.GetByteArrayAsync($"/api/v1/documents/{id}/pdf?format={format}"));
        return string.Concat(document.GetPages().SelectMany(p => p.Letters).Select(l => l.Value)).Replace(" ", string.Empty);
    }

    private async Task<HttpResponseMessage> RegisterAsync(HttpClient client, string ruc, string? url)
    {
        var body = JsonSerializer.SerializeToNode(TestTenant.Registration(ruc, "s", TestTenant.Pfx(ruc, "p"), "p"))!;
        body["consultationUrl"] = url;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tenants") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Platform-Key", api.PlatformKey);
        return await client.SendAsync(request);
    }

    private static async Task<HttpClient> AsTenantAsync(HttpClient client, HttpResponseMessage registration)
    {
        var body = await registration.Content.ReadAsStringAsync();
        registration.StatusCode.Should().Be(HttpStatusCode.Created, body);
        client.DefaultRequestHeaders.Add("X-Api-Key", (string)JsonNode.Parse(body)!["apiKey"]!);
        return client;
    }

    [Fact]
    public async Task Put_ThenDelete_ChangesTheFooterOfEveryFormat()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var id = await IssueAsync(tenant);
        (await StoredAsync(tenant.Client)).Should().BeNull();

        var response = await SetAsync(tenant.Client, "https://first.example/consulta");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await SetAsync(tenant.Client, "https://second.example/consulta")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredAsync(tenant.Client)).Should().Be("https://second.example/consulta");
        foreach (var format in Formats)
        {
            (await PdfTextAsync(tenant.Client, id, format)).Should().Contain("https://second.example/consulta", format)
                .And.NotContain(Fallback).And.NotContain("first.example");
        }

        (await tenant.Client.DeleteAsync(Route)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await tenant.Client.DeleteAsync(Route)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await StoredAsync(tenant.Client)).Should().BeNull();
        foreach (var format in Formats)
        {
            (await PdfTextAsync(tenant.Client, id, format)).Should().Contain(Fallback, format).And.NotContain("second.example");
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("botica.example")]
    [InlineData("https://user:pass@botica.example")]
    [InlineData("https://botica.example/a\r\nb")]
    [InlineData("https://botica.example/\u0007")]
    [InlineData("javascript:alert(1)")]
    public async Task Put_UnsafeAddress_Answers400AndKeepsTheStoredOne(string? url)
    {
        var tenant = await TestTenant.CreateAsync(api);
        await SetAsync(tenant.Client, "https://kept.example");

        var response = await SetAsync(tenant.Client, url);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Tenant.ConsultationUrl.Invalid");
        (await StoredAsync(tenant.Client)).Should().Be("https://kept.example");
    }

    [Fact]
    public async Task Put_OverlongAddress_Answers400()
    {
        var tenant = await TestTenant.CreateAsync(api);

        var response = await SetAsync(tenant.Client, "https://botica.example/" + new string('a', 200));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await StoredAsync(tenant.Client)).Should().BeNull();
    }

    [Fact]
    public async Task Register_WithAddress_StoresItAndRefusesABadOne()
    {
        var refused = await RegisterAsync(api.Client(), TestTenant.NewRuc(), "https://user@botica.example");
        var client = api.Client();

        await AsTenantAsync(client, await RegisterAsync(client, TestTenant.NewRuc(), "https://botica.example/consulta"));

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("Tenant.ConsultationUrl.Invalid");
        (await StoredAsync(client)).Should().Be("https://botica.example/consulta");
    }

    [Fact]
    public async Task ConsultationUrl_OfOneTenant_IsInvisibleAndUntouchableByAnother()
    {
        var first = await TestTenant.CreateAsync(api);
        var second = await TestTenant.CreateAsync(api);
        var id = await IssueAsync(second);
        await SetAsync(first.Client, "https://first.example");

        (await StoredAsync(second.Client)).Should().BeNull();
        (await PdfTextAsync(second.Client, id, "ticket80")).Should().Contain(Fallback).And.NotContain("first.example");
        (await second.Client.DeleteAsync(Route)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await StoredAsync(first.Client)).Should().Be("https://first.example");
        await SetAsync(second.Client, "https://second.example");
        (await StoredAsync(first.Client)).Should().Be("https://first.example");
    }

    [Fact]
    public async Task ConsultationUrl_WithoutTenantCredentials_Answers401()
    {
        var anonymous = api.Client();
        var platform = api.Client();
        platform.DefaultRequestHeaders.Add("X-Platform-Key", api.PlatformKey);

        foreach (var client in new[] { anonymous, platform })
        {
            (await client.GetAsync(Route)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await SetAsync(client, "https://botica.example")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await client.DeleteAsync(Route)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task Get_Pdf_UsesTheTenantAddressBeforeTheConfiguredOne()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var id = await IssueAsync(tenant);
        await using var host = api.Configure(b => b.UseSetting("Pdf:ConsultationUrl", "https://global.example/c"));
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", tenant.ApiKey);

        (await PdfTextAsync(client, id, "a4")).Should().Contain("https://global.example/c");
        await SetAsync(client, "https://own.example/c");
        (await PdfTextAsync(client, id, "a4")).Should().Contain("https://own.example/c").And.NotContain("global.example");
    }

    [Fact]
    public async Task Put_PlainHttp_IsAcceptedInDevelopmentOnly()
    {
        var tenant = await TestTenant.CreateAsync(api);
        await using var qa = api.Configure(b => b.UseEnvironment("QA").UseSetting("ForwardedHeaders:NoProxy", "true"));
        var options = new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") };
        var client = qa.CreateClient(options);
        client.DefaultRequestHeaders.Add("X-Api-Key", tenant.ApiKey);

        (await SetAsync(tenant.Client, "http://localhost:3000/consulta")).StatusCode.Should().Be(HttpStatusCode.OK);
        var refused = await SetAsync(client, "http://botica.example");
        var registration = await RegisterAsync(qa.CreateClient(options), TestTenant.NewRuc(), "http://botica.example");

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        registration.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SetAsync(client, "https://botica.example")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("QA")]
    [InlineData("Production")]
    public void Start_WithAnHttpConfiguredAddressOutsideDevelopment_Fails(string environment)
    {
        var start = () =>
        {
            using var host = api.Configure(b => b.UseEnvironment(environment)
                .UseSetting("ForwardedHeaders:NoProxy", "true")
                .UseSetting("Pdf:ConsultationUrl", "http://global.example/c"));
            _ = host.Server;
        };

        start.Should().Throw<Exception>().Which.ToString().Should().Contain("Pdf consultation URLs must be https");
    }
}
