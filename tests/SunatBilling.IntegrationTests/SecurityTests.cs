using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SunatBilling.Infrastructure.Webhooks;
using SunatBilling.IntegrationTests.Support;

namespace SunatBilling.IntegrationTests;

[Collection(ApiCollection.Name)]
public class SecurityTests(ApiFixture api)
{
    [Fact]
    public async Task EveryEndpoint_FromAnotherTenant_SeesAndChangesNothing()
    {
        var owner = await TestTenant.CreateAsync(api);
        var intruder = await TestTenant.CreateAsync(api);
        var invoice = (await owner.InvoiceAsync(TestTenant.Invoice("sale-1"))).Body;
        var second = (await owner.InvoiceAsync(TestTenant.Invoice("sale-2"))).Body;
        var id = (string)invoice["id"]!;
        var (_, Body) = await owner.PostAsync(
            "/api/v1/documents/voided", new { externalId = "void-1", documents = new[] { new { documentId = (string)second["id"]!, reason = "ERROR" } } });
        var batch = (string)Body["batches"]![0]!["id"]!;
        var hook = await owner.PostAsync("/api/v1/webhooks", new { url = "https://example.com/owner", events = new[] { "document.accepted" } });
        var hookId = (string)hook.Body["id"]!;
        var token = (string)(await intruder.PostAsync("/api/v1/auth/token", new { })).Body["accessToken"]!;
        var bearer = api.Client();
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        foreach (var client in new[] { intruder.Client, bearer })
        {
            foreach (var path in new[]
            {
                $"/api/v1/documents/{id}", $"/api/v1/documents/{id}/xml", $"/api/v1/documents/{id}/cdr", $"/api/v1/documents/{id}/pdf",
                $"/api/v1/documents/voided/{batch}"
            })
            {
                (await client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound, path);
            }

            (await client.DeleteAsync($"/api/v1/webhooks/{hookId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.GetStringAsync("/api/v1/webhooks")).Should().NotContain(hookId).And.NotContain("example.com/owner");
            var stolenVoid = await client.PostAsJsonAsync(
                "/api/v1/documents/voided", new { externalId = "x", documents = new[] { new { documentId = id, reason = "ERROR" } } });
            stolenVoid.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await intruder.CreditNoteAsync(TestTenant.Note("nc-x", invoice, 1m))).Status.Should().Be(422);
        (await intruder.PostAsync("/api/v1/documents/debit-notes", TestTenant.Note("nd-x", invoice, 1m))).Status.Should().Be(422);
        var own = await intruder.InvoiceAsync(TestTenant.Invoice("sale-1"));
        own.Status.Should().Be(201);
        ((int)own.Body["number"]!).Should().Be(1);
        ((string)own.Body["id"]!).Should().NotBe(id);
        (await owner.GetAsync($"/api/v1/documents/{id}")).Body["status"]!.ToString().Should().Be("Accepted");
        (await owner.Client.GetStringAsync("/api/v1/webhooks")).Should().Contain(hookId);
    }

    private string Jwt(string subject, string tenant, DateTime expires, string? key = null, string audience = "sunat-billing-api") =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "sunat-billing-api",
            Audience = audience,
            NotBefore = expires.AddMinutes(-15),
            IssuedAt = expires.AddMinutes(-15),
            Expires = expires,
            Claims = new Dictionary<string, object> { ["sub"] = subject, ["tid"] = tenant },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key ?? api.JwtSigningKey)), SecurityAlgorithms.HmacSha256)
        });

    private async Task<HttpStatusCode> WithBearer(string token)
    {
        var client = api.Client();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return (await client.GetAsync("/api/v1/webhooks")).StatusCode;
    }

    [Fact]
    public async Task Bearer_ExpiredForgedOrManipulatedTokens_AreRejected()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var other = await TestTenant.CreateAsync(api);
        var keyId = (await api.QueryAsync<Guid>("SELECT Id FROM dbo.ApiKeys WHERE TenantId = @Id", new { tenant.Id })).Single().ToString();
        var valid = Jwt(keyId, tenant.Id.ToString(), DateTime.UtcNow.AddMinutes(10));
        var parts = valid.Split('.');
        var payload = Base64UrlEncoder.Decode(parts[1]).Replace(tenant.Id.ToString(), other.Id.ToString());
        var none = Base64UrlEncoder.Encode(/*lang=json,strict*/ "{\"alg\":\"none\",\"typ\":\"JWT\"}") + "." + parts[1] + ".";

        (await WithBearer(valid)).Should().Be(HttpStatusCode.OK);
        string[] bad =
        [
            Jwt(keyId, tenant.Id.ToString(), DateTime.UtcNow.AddMinutes(-2)),
            Jwt(keyId, tenant.Id.ToString(), DateTime.UtcNow.AddMinutes(10), ApiFixture.Secret()),
            Jwt(keyId, tenant.Id.ToString(), DateTime.UtcNow.AddMinutes(10), audience: "other"),
            Jwt(keyId, other.Id.ToString(), DateTime.UtcNow.AddMinutes(10)),
            Jwt(Guid.NewGuid().ToString(), tenant.Id.ToString(), DateTime.UtcNow.AddMinutes(10)),
            parts[0] + "." + Base64UrlEncoder.Encode(payload) + "." + parts[2],
            none,
            "garbage"
        ];
        foreach (var token in bad)
        {
            (await WithBearer(token)).Should().Be(HttpStatusCode.Unauthorized, token);
        }

        await api.ExecuteAsync("UPDATE dbo.ApiKeys SET RevokedAt = SYSUTCDATETIME() WHERE TenantId = @Id", new { tenant.Id });
        (await WithBearer(valid)).Should().Be(HttpStatusCode.Unauthorized);
        (await tenant.Client.GetAsync("/api/v1/webhooks")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ApiKey_InvalidVariants_AreRejected_AndInactiveTenantToo()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var key = tenant.ApiKey;
        string[] bad = [key[..^1], key + "x", key[..13] + new string('A', 43), "sbk_", "x", new string('a', 4000), key.ToUpperInvariant()];

        foreach (var value in bad)
        {
            var client = api.Client();
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Api-Key", value);
            var response = await client.GetAsync("/api/v1/webhooks");
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, value);
            (await response.Content.ReadAsStringAsync()).Should().Contain("Auth.ApiKey.Invalid");
        }

        await api.ExecuteAsync("UPDATE dbo.Tenants SET IsActive = 0 WHERE Id = @Id", new { tenant.Id });
        (await tenant.Client.GetAsync("/api/v1/webhooks")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PlatformKeyAndRotation_RespectTheirSchemes()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var ruc = TestTenant.NewRuc();
        var body = TestTenant.Registration(ruc, "s", TestTenant.Pfx(ruc, "p"), "p");
        var withTenantKey = await tenant.Client.PostAsJsonAsync("/api/v1/tenants", body);
        var wrong = api.Client();
        wrong.DefaultRequestHeaders.Add("X-Platform-Key", api.PlatformKey + "x");
        var token = (string)(await tenant.PostAsync("/api/v1/auth/token", new { })).Body["accessToken"]!;
        var bearer = api.Client();
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var platform = api.Client();
        platform.DefaultRequestHeaders.Add("X-Platform-Key", api.PlatformKey);

        withTenantKey.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await wrong.PostAsJsonAsync("/api/v1/tenants", body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await platform.GetAsync("/api/v1/webhooks")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await bearer.PostAsync("/api/v1/tenants/me/api-keys/rotate", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var (_, Body) = await tenant.PostAsync("/api/v1/tenants/me/api-keys/rotate", new { });
        var fresh = api.Client();
        fresh.DefaultRequestHeaders.Add("X-Api-Key", (string)Body["apiKey"]!);
        (await fresh.GetAsync("/api/v1/webhooks")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await tenant.Client.GetAsync("/api/v1/webhooks")).StatusCode.Should().Be(HttpStatusCode.OK);
        await api.ExecuteAsync("UPDATE dbo.ApiKeys SET ExpiresAt = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE ExpiresAt IS NOT NULL AND TenantId = @Id", new { tenant.Id });
        (await tenant.Client.GetAsync("/api/v1/webhooks")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Register_BadCertificatesOrDuplicatedRuc_AreRejected()
    {
        var existing = await TestTenant.CreateAsync(api);
        var platform = api.Client();
        platform.DefaultRequestHeaders.Add("X-Platform-Key", api.PlatformKey);
        async Task<string> Try(string ruc, string pfx, string password)
        {
            var response = await platform.PostAsJsonAsync("/api/v1/tenants", TestTenant.Registration(ruc, "s", pfx, password));
            return (string)(await TestTenant.Read(response)).Body["code"]!;
        }

        var ruc = TestTenant.NewRuc();
        (await Try(existing.Ruc, TestTenant.Pfx(existing.Ruc, "p"), "p")).Should().Be("Tenant.Ruc.Duplicated");
        (await Try(ruc, TestTenant.Pfx(ruc, "p"), "wrong")).Should().Be("Tenant.Certificate.WrongPassword");
        (await Try(ruc, Convert.ToBase64String(RandomNumberGenerator.GetBytes(500)), "p")).Should().Be("Tenant.Certificate.Invalid");
        (await Try(ruc, "not base64!!", "p")).Should().Be("Tenant.Certificate.Invalid");
        (await Try(ruc, Convert.ToBase64String(new byte[70_000]), "p")).Should().Be("Tenant.Certificate.Invalid");
        (await Try(ruc, TestTenant.Pfx(ruc, "p", keyBits: 1024), "p")).Should().Be("Tenant.Certificate.Invalid");
        (await Try(ruc, TestTenant.Pfx(ruc, "p", fromDays: -30, toDays: -1), "p")).Should().Be("Tenant.Certificate.Expired");
    }

    [Fact]
    public async Task Secrets_AreNeverLoggedReturnedOrStoredInClear()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var token = (string)(await tenant.PostAsync("/api/v1/auth/token", new { })).Body["accessToken"]!;
        var (Status, Body) = await tenant.PostAsync("/api/v1/webhooks", new { url = "https://example.com/secret", events = new[] { "document.accepted" } });
        var secret = (string)Body["secret"]!;
        api.Sunat.Script(tenant.Ruc, _ => FakeSunat.Fault("0102"));
        var failed = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        api.Sunat.Reset(tenant.Ruc);
        var repeated = await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => tenant.InvoiceAsync(TestTenant.Invoice("sale-2"))));
        await api.DispatchWebhooksAsync();
        var duplicated = await tenant.PostAsync("/api/v1/webhooks", new { url = "https://example.com/secret", events = new[] { "document.accepted" } });

        duplicated.Status.Should().Be(409);
        var logs = string.Join('\n', api.Logs);
        var responses = failed.Body.ToJsonString() + repeated.Body.ToJsonString() + duplicated.Body.ToJsonString()
            + await tenant.Client.GetStringAsync("/api/v1/webhooks");
        foreach (var value in new[]
        {
            tenant.SolPassword, tenant.PfxPassword, tenant.PfxBase64[..60], tenant.ApiKey, api.PlatformKey, api.JwtSigningKey, api.MasterKey, token, secret,
            "CLIENTE RESERVADO", "20123456786", "wsse:Password", "<Invoice"
        })
        {
            logs.Should().NotContain(value);
        }

        foreach (var value in new[] { tenant.SolPassword, tenant.PfxPassword, tenant.ApiKey, secret })
        {
            responses.Should().NotContain(value);
        }

        var stored = await api.QueryAsync<string>(
            """
            SELECT CONVERT(varchar(max), SolPasswordCipher, 2) FROM dbo.TenantCredentials
            UNION ALL SELECT CONVERT(varchar(max), PasswordCipher, 2) FROM dbo.TenantCertificates
            UNION ALL SELECT CONVERT(varchar(max), SecretCipher, 2) FROM dbo.WebhookEndpoints
            UNION ALL SELECT CONVERT(varchar(max), CONVERT(varbinary(max), ISNULL(Message, N'')), 2) FROM dbo.SubmissionLogs
            """);
        var all = string.Concat(stored);
        foreach (var value in new[] { tenant.SolPassword, tenant.PfxPassword, secret })
        {
            all.Should().NotContain(Convert.ToHexString(Encoding.UTF8.GetBytes(value)));
            all.Should().NotContain(Convert.ToHexString(Encoding.Unicode.GetBytes(value)));
        }
    }

    [Fact]
    public async Task Webhooks_Delivery_IsSignedRetriedAndGivenUp()
    {
        var tenant = await TestTenant.CreateAsync(api);
        var url = $"https://example.com/{tenant.Ruc}";
        var (Status, Body) = await tenant.PostAsync("/api/v1/webhooks", new { url, events = new[] { "document.accepted" } });
        var secret = Encoding.UTF8.GetBytes((string)Body["secret"]!);
        api.Webhooks.Answers[url] = HttpStatusCode.Found;
        await tenant.InvoiceAsync(TestTenant.Invoice("sale-1"));

        for (var attempt = 0; attempt < 8; attempt++)
        {
            await api.ExecuteAsync(
                "UPDATE dbo.WebhookDeliveries SET NextAttemptAt = DATEADD(SECOND, -5, SYSUTCDATETIME()), LockedUntil = NULL WHERE TenantId = @Id AND Status = 'Pending'",
                new { tenant.Id });
            await api.DispatchWebhooksAsync();
        }

        var received = api.Webhooks.Received.Where(r => r.Url == url).ToList();
        received.Should().HaveCount(7);
        received.Select(r => r.Id).Distinct().Should().ContainSingle();
        var parts = received[0].Signature.Split(',').Select(p => p.Split('=')[1]).ToArray();
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes($"{parts[0]}.{received[0].Body}")));
        parts[1].Should().Be(expected);
        (await api.QueryAsync<string>("SELECT Status FROM dbo.WebhookDeliveries WHERE TenantId = @Id", new { tenant.Id })).Should().Equal("Failed");
    }

    [Theory]
    [InlineData("http://example.com/h")]
    [InlineData("https://example.com:8443/h")]
    [InlineData("https://user:pass@example.com/h")]
    [InlineData("https://localhost/h")]
    [InlineData("https://127.0.0.1/h")]
    [InlineData("https://2130706433/h")]
    [InlineData("https://0x7f.1/h")]
    [InlineData("https://[::1]/h")]
    [InlineData("https://[::ffff:169.254.169.254]/h")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://localhost./h")]
    [InlineData("https://does-not-exist.invalid/h")]
    [InlineData("file:///etc/passwd")]
    [InlineData("//example.com/h")]
    public async Task Webhooks_UnsafeUrl_IsRefused(string url)
    {
        var tenant = await TestTenant.CreateAsync(api);

        var (Status, Body) = await tenant.PostAsync("/api/v1/webhooks", new { url, events = new[] { "document.accepted" } });

        Status.Should().Be(400, Body.ToJsonString());
        ((string)Body["code"]!).Should().Be("Webhook.Url.NotAllowed");
    }

    [Theory]
    [InlineData("10.1.2.3")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("100.64.0.1")]
    [InlineData("168.63.129.16")]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("224.0.0.1")]
    [InlineData("fd00::1")]
    [InlineData("fe80::1")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("2002:7f00:1::")]
    public void PublicAddress_InternalRanges_AreNotPublic(string address) => PublicAddress.IsPublic(IPAddress.Parse(address)).Should().BeFalse();

    [Fact]
    public async Task WebhookHandler_HostResolvingToLoopback_IsRefusedAtConnectTime()
    {
        using var client = new HttpClient(WebhookHttpHandler.Create(false));

        var send = () => client.GetAsync("https://localhost/h");

        (await send.Should().ThrowAsync<HttpRequestException>()).Which.ToString().Should().Contain("public addresses");
    }

    [Fact]
    public async Task Webhooks_SixthEndpoint_IsRefused()
    {
        var tenant = await TestTenant.CreateAsync(api);
        for (var i = 0; i < 5; i++)
        {
            (await tenant.PostAsync("/api/v1/webhooks", new { url = $"https://example.com/{i}", events = new[] { "void.rejected" } })).Status.Should().Be(201);
        }

        var (Status, _) = await tenant.PostAsync("/api/v1/webhooks", new { url = "https://example.com/6", events = new[] { "void.rejected" } });

        Status.Should().Be(409);
    }
}
