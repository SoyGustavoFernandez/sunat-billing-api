using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SunatBilling.IntegrationTests;

// Smoke tests without a database
public class ApiSmokeTests(ApiSmokeTests.Factory factory) : IClassFixture<ApiSmokeTests.Factory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task HealthLive_Anonymous_ReturnsOk()
    {
        var response = await _client.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Documents_WithoutCredentials_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync($"/api/v1/documents/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Auth.Required");
    }

    [Fact]
    public async Task Swagger_Development_DescribesTheEndpoints()
    {
        var document = await _client.GetStringAsync("/swagger/v1/swagger.json");

        document.Should().Contain("/api/v1/documents/invoices").And.Contain("X-Api-Key");
    }

    [Theory]
    [InlineData("/api/v1/tenants", "post")]
    [InlineData("/api/v1/tenants/me/credentials", "put")]
    public async Task Swagger_SolExample_UsesPlaceholderAndPointsToReadme(string path, string method)
    {
        var document = JsonNode.Parse(await _client.GetStringAsync("/swagger/v1/swagger.json"))!;
        var operation = document["paths"]![path]![method]!;
        var example = operation["requestBody"]!["content"]!["application/json"]!["example"]!;
        var sol = path == "/api/v1/tenants" ? example["sol"]! : example;

        ((string)sol["password"]!).Should().Be("CLAVE_SOL_PRUEBAS");
        ((string)operation["description"]!).Should().Contain("CLAVE_SOL_PRUEBAS").And.Contain("README.md");
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            static string Random()
            {
                return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            }

            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", "Server=127.0.0.1,1;Database=none;Integrated Security=true;Connect Timeout=1");
            builder.UseSetting("Auth:PlatformKey", Random());
            builder.UseSetting("Auth:JwtSigningKey", Random());
            builder.UseSetting("Encryption:ActiveKeyId", "k1");
            builder.UseSetting("Encryption:Keys:k1", Random());
            builder.UseSetting("Submission:WorkerEnabled", "false");
            builder.UseSetting("Webhooks:DispatcherEnabled", "false");
        }
    }
}
