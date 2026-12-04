using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using SunatBilling.IntegrationTests.Support;
using Testcontainers.MsSql;

namespace SunatBilling.IntegrationTests.Beta;

// The real API on a throwaway database, talking to SUNAT Beta over the network
public sealed class BetaApi : IAsyncDisposable
{
    private MsSqlContainer _sql = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;
    private string _connectionString = string.Empty;

    public string Ruc { get; private set; } = string.Empty;

    public static async Task<BetaApi> StartAsync()
    {
        var settings = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Beta", "sunat-beta.example.json")))!;
        var api = new BetaApi { Ruc = (string)settings["ruc"]!, _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build() };
        await api._sql.StartAsync();
        var connectionString = new SqlConnectionStringBuilder(api._sql.GetConnectionString()) { InitialCatalog = "SunatBilling" }.ConnectionString;
        ApiFixture.Migrate(connectionString);
        api._connectionString = connectionString;
        var platformKey = ApiFixture.Secret();
        api._factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("Auth:PlatformKey", platformKey);
            builder.UseSetting("Auth:JwtSigningKey", ApiFixture.Secret());
            builder.UseSetting("Encryption:ActiveKeyId", "k1");
            builder.UseSetting("Encryption:Keys:k1", ApiFixture.Secret());
            builder.UseSetting("Webhooks:DispatcherEnabled", "false");
            builder.UseSetting("Sunat:TimeoutSeconds", "60");
        });
        api._client = api._factory.CreateClient();
        api._client.Timeout = TimeSpan.FromMinutes(3);
        await api.RegisterAsync(platformKey, (string)settings["solUser"]!, (string)settings["solPassword"]!);
        return api;
    }

    public async Task<BetaEvidence> IssueAsync(string url, JsonNode body, string title)
    {
        var sentAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5));
        var (status, document) = await TestTenant.Read(await _client.PostAsJsonAsync(url, body));
        status.Should().BeOneOf([201, 202], document.ToJsonString());
        var id = (string)document["id"]!;

        // The background worker finishes what SUNAT did not answer in line
        for (var i = 0; i < 90 && (string)document["status"]! is "Pending" or "Sending"; i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            (_, document) = await TestTenant.Read(await _client.GetAsync($"/api/v1/documents/{id}"));
        }

        var xml = await _client.GetByteArrayAsync($"/api/v1/documents/{id}/xml");
        var cdr = await _client.GetAsync($"/api/v1/documents/{id}/cdr");
        var notes = document["sunat"]?["notes"] is JsonArray list ? string.Join(" | ", list.Select(n => (string)n!)) : string.Empty;
        return new BetaEvidence(
            title,
            document,
            (string)document["fullNumber"]!,
            (string)document["status"]!,
            (string?)document["sunat"]?["responseCode"],
            (string?)document["sunat"]?["description"] ?? document["error"]?.ToJsonString(),
            notes,
            (string)document["digestValue"]!,
            xml,
            cdr.IsSuccessStatusCode ? await cdr.Content.ReadAsByteArrayAsync() : null,
            sentAt,
            $"{Ruc}-{(string)document["documentType"]!}-{(string)document["fullNumber"]!}");
    }

    // Voids through the public API and waits for the background worker to resolve every ticket
    public Task<IReadOnlyList<BetaEvidence>> VoidAsync(params BetaEvidence[] targets) => VoidAsync("ERROR EN LA EMISION", targets);

    public async Task<IReadOnlyList<BetaEvidence>> VoidAsync(string reason, params BetaEvidence[] targets)
    {
        await SeedBatchSequencesAsync();
        var sentAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5));
        var request = new
        {
            externalId = $"beta-void-{Guid.NewGuid():N}",
            documents = targets.Select(t => new { documentId = (string)t.Document["id"]!, reason }).ToArray()
        };
        var (status, body) = await TestTenant.Read(await _client.PostAsJsonAsync("/api/v1/documents/voided", request));
        status.Should().Be(202, body.ToJsonString());

        var evidence = new List<BetaEvidence>();
        foreach (var created in (JsonArray)body["batches"]!)
        {
            var id = (string)created!["id"]!;
            var batch = created;
            for (var i = 0; i < 120 && (string)batch["status"]! is "Pending" or "Sending" or "AwaitingTicket"; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
                (_, batch) = await TestTenant.Read(await _client.GetAsync($"/api/v1/documents/voided/{id}"));
            }

            var identifier = (string)batch["identifier"]!;
            var xml = await FileAsync(id, "Xml") ?? throw new InvalidOperationException("The batch XML is missing.");
            var notes = batch["sunat"]?["notes"] is JsonArray list ? string.Join(" | ", list.Select(n => (string)n!)) : string.Empty;
            evidence.Add(new BetaEvidence(
                (string)batch["kind"]! == "RA" ? "Comunicación de baja" : "Resumen diario (anulación de boleta)",
                batch,
                identifier,
                (string)batch["status"]!,
                (string?)batch["sunat"]?["responseCode"],
                (string?)batch["sunat"]?["description"] ?? batch["error"]?.ToJsonString(),
                notes,
                XDocument.Load(new MemoryStream(xml)).Descendants().First(e => e.Name.LocalName == "DigestValue").Value,
                xml,
                await FileAsync(id, "Cdr"),
                sentAt,
                $"{Ruc}-{identifier}",
                (string?)batch["ticket"]));
        }

        return evidence;
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _sql.DisposeAsync();
    }

    // The public test RUC is shared, a random start avoids batch identifiers already used today
    private async Task SeedBatchSequencesAsync()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.ExecuteAsync(
            """
            INSERT INTO dbo.Series (TenantId, DocumentType, Series, LastNumber, UpdatedAt)
            SELECT Id, kind, @Day, @Start, SYSUTCDATETIME() FROM dbo.Tenants CROSS JOIN (VALUES ('RA'), ('RC')) AS kinds (kind)
            """,
            new
            {
                Day = DateTime.UtcNow.AddHours(-5).ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                Start = Random.Shared.Next(1000, 90_000)
            });
    }

    // Batches have no download endpoint, the stored files are read from the database
    private async Task<byte[]?> FileAsync(string batchId, string kind)
    {
        await using var connection = new SqlConnection(_connectionString);
        return await connection.QuerySingleOrDefaultAsync<byte[]>(
            "SELECT Content FROM dbo.DocumentFiles WHERE VoidBatchId = @batchId AND Kind = @kind", new { batchId, kind });
    }

    private async Task RegisterAsync(string platformKey, string solUser, string solPassword)
    {
        var pfxPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var registration = TestTenant.Registration(Ruc, solPassword, TestTenant.Pfx(Ruc, pfxPassword), pfxPassword, solUser);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tenants") { Content = JsonContent.Create(registration) };
        request.Headers.Add("X-Platform-Key", platformKey);
        var response = await _client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        _client.DefaultRequestHeaders.Add("X-Api-Key", (string)JsonNode.Parse(body)!["apiKey"]!);
    }
}
