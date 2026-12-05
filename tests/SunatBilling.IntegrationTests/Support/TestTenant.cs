using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;

namespace SunatBilling.IntegrationTests.Support;

public sealed class TestTenant
{
    private static int _sequence = Random.Shared.Next(1000, 9000);

    public required Guid Id { get; init; }
    public required string Ruc { get; init; }
    public required string ApiKey { get; init; }
    public required string SolPassword { get; init; }
    public required string PfxPassword { get; init; }
    public required string PfxBase64 { get; init; }
    public required HttpClient Client { get; init; }

    public static string Today => DateTime.UtcNow.AddHours(-5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static string RandomSecret() => RandomNumberGenerator.GetHexString(32);

    public static string NewRuc()
    {
        var body = "20" + Interlocked.Increment(ref _sequence).ToString("00000000", System.Globalization.CultureInfo.InvariantCulture);
        int[] weights = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        var sum = weights.Select((w, i) => (body[i] - '0') * w).Sum();
        return body + ((11 - (sum % 11)) % 10);
    }

    public static string Pfx(string ruc, string password, int keyBits = 2048, int fromDays = -1, int toDays = 30)
    {
        using var rsa = RSA.Create(keyBits);
        var request = new CertificateRequest($"CN=PRUEBA, OU={ruc}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(fromDays), DateTimeOffset.UtcNow.AddDays(toDays));
        return Convert.ToBase64String(certificate.Export(X509ContentType.Pfx, password));
    }

    public static object Registration(string ruc, string solPassword, string pfx, string pfxPassword, string solUser = "MODDATOS") => new
    {
        ruc,
        legalName = "EMPRESA FICTICIA S.A.C.",
        tradeName = "BOTICA FICTICIA",
        address = new { ubigeo = "150101", department = "LIMA", province = "LIMA", district = "LIMA", addressLine = "AV. DE PRUEBA 123" },
        sol = new { user = solUser, password = solPassword },
        certificate = new { pfxBase64 = pfx, password = pfxPassword }
    };

    public static async Task<TestTenant> CreateAsync(ApiFixture api)
    {
        var ruc = NewRuc();
        var solPassword = RandomSecret();
        var pfxPassword = RandomSecret();
        var pfx = Pfx(ruc, pfxPassword);
        var client = api.Client();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tenants")
        {
            Content = JsonContent.Create(Registration(ruc, solPassword, pfx, pfxPassword))
        };
        request.Headers.Add("X-Platform-Key", api.PlatformKey);
        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        var json = JsonNode.Parse(body)!;
        var key = (string)json["apiKey"]!;
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return new TestTenant
        {
            Id = (Guid)json["tenantId"]!,
            Ruc = ruc,
            ApiKey = key,
            SolPassword = solPassword,
            PfxPassword = pfxPassword,
            PfxBase64 = pfx,
            Client = client
        };
    }

    public static JsonObject Invoice(string externalId, string series = "F001", string type = "01", decimal price = 10m, decimal quantity = 1m, int? number = null)
    {
        var invoice = new JsonObject
        {
            ["externalId"] = externalId,
            ["documentType"] = type,
            ["series"] = series,
            ["issueDate"] = Today,
            ["pricesIncludeIgv"] = true,
            ["lines"] = new JsonArray(Line(price, quantity))
        };
        if (type == "01")
        {
            invoice["customer"] = new JsonObject { ["documentType"] = "6", ["documentNumber"] = "20123456786", ["name"] = "CLIENTE RESERVADO S.A.C." };
        }

        if (number is not null)
        {
            invoice["number"] = number;
        }

        return invoice;
    }

    public static JsonObject Line(decimal price, decimal quantity = 1m) =>
        new() { ["description"] = "PRODUCTO FICTICIO", ["quantity"] = quantity, ["unitPrice"] = price };

    public static JsonObject Note(string externalId, JsonNode affected, decimal price, string series = "F001", string reasonCode = "01") => new()
    {
        ["externalId"] = externalId,
        ["series"] = series,
        ["issueDate"] = Today,
        ["pricesIncludeIgv"] = true,
        ["affectedDocument"] = new JsonObject
        {
            ["documentType"] = (string)affected["documentType"]!,
            ["series"] = (string)affected["series"]!,
            ["number"] = (int)affected["number"]!
        },
        ["reasonCode"] = reasonCode,
        ["reason"] = "ANULACION DE PRUEBA",
        ["lines"] = new JsonArray(Line(price))
    };

    public Task<(int Status, JsonNode Body)> InvoiceAsync(JsonNode body) => PostAsync("/api/v1/documents/invoices", body);

    public Task<(int Status, JsonNode Body)> CreditNoteAsync(JsonNode body) => PostAsync("/api/v1/documents/credit-notes", body);

    public async Task<(int Status, JsonNode Body)> PostAsync(string url, object body) => await Read(await Client.PostAsJsonAsync(url, body));

    public async Task<(int Status, JsonNode Body)> GetAsync(string url) => await Read(await Client.GetAsync(url));

    public static async Task<(int Status, JsonNode Body)> Read(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return ((int)response.StatusCode, text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!);
    }
}
