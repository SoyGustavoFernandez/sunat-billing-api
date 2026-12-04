using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using Dapper;
using DbUp;
using DbUp.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Services;
using SunatBilling.Infrastructure.Sunat;
using SunatBilling.Infrastructure.Webhooks;
using Testcontainers.MsSql;

namespace SunatBilling.IntegrationTests.Support;

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}

// One SQL Server container and one API host shared by every integration test
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private WebApplicationFactory<Program> _factory = null!;

    public string ConnectionString { get; private set; } = string.Empty;
    public string PlatformKey { get; } = Secret();
    public string JwtSigningKey { get; } = Secret();
    public string MasterKey { get; } = Secret();
    public FakeSunat Sunat { get; } = new();
    public FakeWebhookTarget Webhooks { get; } = new();
    public ConcurrentQueue<string> Logs { get; } = new();
    public IServiceProvider Services => _factory.Services;

    public static string Secret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public async Task InitializeAsync()
    {
        await _sql.StartAsync();
        ConnectionString = new SqlConnectionStringBuilder(_sql.GetConnectionString()) { InitialCatalog = "SunatBilling" }.ConnectionString;
        Migrate(ConnectionString);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", ConnectionString);
            builder.UseSetting("Auth:PlatformKey", PlatformKey);
            builder.UseSetting("Auth:JwtSigningKey", JwtSigningKey);
            builder.UseSetting("Encryption:ActiveKeyId", "k1");
            builder.UseSetting("Encryption:Keys:k1", MasterKey);
            builder.UseSetting("Submission:WorkerEnabled", "false");
            builder.UseSetting("Webhooks:DispatcherEnabled", "false");
            builder.UseSetting("Sunat:TimeoutSeconds", "3");
            builder.UseSetting("RateLimiting:TenantPerMinute", "100000");
            builder.UseSetting("RateLimiting:TokenPerMinute", "100000");
            builder.UseSetting("RateLimiting:RegistrationPerMinute", "100000");
            builder.UseSetting("RateLimiting:AuthFailuresPerMinute", "100000");
            builder.ConfigureLogging(logging => logging.AddProvider(new CapturingLoggerProvider(Logs)));
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient(SunatHttpClients.Submit).ConfigurePrimaryHttpMessageHandler(() => Sunat);
                services.AddHttpClient(SunatHttpClients.Query).ConfigurePrimaryHttpMessageHandler(() => Sunat);
                services.AddHttpClient(WebhookDispatcher.ClientName).ConfigurePrimaryHttpMessageHandler(() => Webhooks);
            });
        });
        _ = _factory.Server;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _sql.DisposeAsync();
    }

    public HttpClient Client() => _factory.CreateClient();

    // A second host over the same database with extra settings
    public WebApplicationFactory<Program> Configure(Action<IWebHostBuilder> settings) => _factory.WithWebHostBuilder(settings);

    // The second run replays every script without the journal, which proves they are idempotent
    public static void Migrate(string connectionString)
    {
        EnsureDatabase.For.SqlDatabase(connectionString);
        var scripts = Assembly.Load("SunatBilling.DbUp");
        var first = DeployChanges.To.SqlDatabase(connectionString).WithScriptsEmbeddedInAssembly(scripts).Build().PerformUpgrade();
        var again = DeployChanges.To.SqlDatabase(connectionString).WithScriptsEmbeddedInAssembly(scripts).JournalTo(new NullJournal()).Build().PerformUpgrade();
        if (!first.Successful || !again.Successful)
        {
            throw first.Error ?? again.Error;
        }
    }

    public async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = new SqlConnection(ConnectionString);
        return (await connection.QueryAsync<T>(sql, parameters)).ToList();
    }

    public async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.ExecuteAsync(sql, parameters);
    }

    // Makes everything pending of the tenant due now and runs the queue as the worker would
    public async Task DrainQueueAsync(Guid tenantId)
    {
        await ExecuteAsync(
            """
            UPDATE dbo.Documents SET NextAttemptAt = DATEADD(SECOND, -5, SYSUTCDATETIME()), LockedUntil = NULL
            WHERE TenantId = @tenantId AND Status IN ('Pending','Sending');
            UPDATE dbo.VoidBatches SET NextAttemptAt = DATEADD(SECOND, -5, SYSUTCDATETIME()), LockedUntil = NULL
            WHERE TenantId = @tenantId AND Status IN ('Pending','Sending','AwaitingTicket');
            """,
            new { tenantId });

        var queue = Services.GetRequiredService<ISubmissionQueue>();
        for (var i = 0; i < 100 && await queue.ClaimNextAsync(CancellationToken.None) is { } item; i++)
        {
            await using var scope = Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(item.TenantId);
            await scope.ServiceProvider.GetRequiredService<SubmissionProcessor>().ProcessAsync(item, CancellationToken.None);
        }
    }

    public async Task DispatchWebhooksAsync()
    {
        var dispatcher = Services.GetRequiredService<WebhookDispatcher>();
        for (var i = 0; i < 500 && await dispatcher.DispatchNextAsync(CancellationToken.None); i++)
        {
            // Everything due is delivered
        }
    }
}

public sealed record ReceivedWebhook(string Url, string Id, string Signature, string Body);

public sealed class FakeWebhookTarget : HttpMessageHandler
{
    public ConcurrentQueue<ReceivedWebhook> Received { get; } = new();

    public ConcurrentDictionary<string, HttpStatusCode> Answers { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        Received.Enqueue(new ReceivedWebhook(
            url,
            request.Headers.GetValues("X-Webhook-Id").Single(),
            request.Headers.GetValues("X-Webhook-Signature").Single(),
            await request.Content!.ReadAsStringAsync(cancellationToken)));
        return new HttpResponseMessage(Answers.GetValueOrDefault(url, HttpStatusCode.OK));
    }
}

public sealed class CapturingLoggerProvider(ConcurrentQueue<string> lines) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Capture(categoryName, lines);

    public void Dispose()
    {
        // Nothing to release
    }

    private sealed class Capture(string category, ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Enqueue($"{logLevel} {category} {formatter(state, exception)} {exception}");
    }
}
