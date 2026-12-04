using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Options;
using SunatBilling.Infrastructure.Pdf;
using SunatBilling.Infrastructure.Persistence;
using SunatBilling.Infrastructure.Security;
using SunatBilling.Infrastructure.Sunat;
using SunatBilling.Infrastructure.Webhooks;
using SunatBilling.Infrastructure.Workers;
using SunatBilling.Infrastructure.Xml;

namespace SunatBilling.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Default is required.");
        }

        services.AddOptions<SunatOptions>().Bind(configuration.GetSection(SunatOptions.Section))
            .Validate(o => Uri.IsWellFormedUriString(o.BillServiceUrl, UriKind.Absolute) && o.TimeoutSeconds is > 0 and < 100, "Invalid Sunat settings.")
            .ValidateOnStart();
        services.AddOptions<SubmissionOptions>().Bind(configuration.GetSection(SubmissionOptions.Section))
            .Validate(o => o.PollSeconds > 0 && o.LeaseSeconds >= 60, "Invalid Submission settings.")
            .ValidateOnStart();
        services.AddOptions<EncryptionOptions>().Bind(configuration.GetSection(EncryptionOptions.Section))
            .Validate(o => o.IsValid(), "Encryption:ActiveKeyId and 32 byte base64 Encryption:Keys are required.")
            .ValidateOnStart();
        services.AddOptions<AuthOptions>().Bind(configuration.GetSection(AuthOptions.Section))
            .Validate(o => o.IsValid(), "Auth:PlatformKey and Auth:JwtSigningKey need at least 32 characters.")
            .ValidateOnStart();
        services.AddOptions<SignatureOptions>().Bind(configuration.GetSection(SignatureOptions.Section))
            .Validate(o => o.IsValid(), "Invalid Signature settings.")
            .ValidateOnStart();
        services.AddOptions<CertificateOptions>().Bind(configuration.GetSection(CertificateOptions.Section));
        services.AddOptions<WebhookOptions>().Bind(configuration.GetSection(WebhookOptions.Section));
        services.AddOptions<PdfOptions>().Bind(configuration.GetSection(PdfOptions.Section))
            .Validate(o => o.IsValid(isDevelopment), "Pdf consultation URLs must be https (http only in Development) of up to 200 characters.")
            .ValidateOnStart();
        services.Configure<ConsultationUrlOptions>(o => o.AllowHttp = isDevelopment);

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new SqlOptions(connectionString));
        // EF logs the whole exception of a failed command, key values included, callers log a summary instead
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString).ConfigureWarnings(warnings => warnings.Ignore(
            CoreEventId.SaveChangesFailed, CoreEventId.QueryIterationFailed, RelationalEventId.CommandError,
            RelationalEventId.ConnectionError, RelationalEventId.TransactionError)));
        services.AddScoped<IApplicationDbContext>(p => p.GetRequiredService<AppDbContext>());
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<ISeriesNumberAllocator, SeriesNumberAllocator>();
        services.AddScoped<ITransactionLock, SqlTransactionLock>();
        services.AddScoped<IDocumentStore, DocumentStore>();
        services.AddSingleton<IDocumentReadRepository, DocumentReadRepository>();
        services.AddSingleton<ISubmissionQueue, SubmissionQueue>();
        services.AddSingleton<IDatabaseErrorInspector, DatabaseErrorInspector>();

        services.AddSingleton<IUblGenerator, UblGenerator>();
        services.AddSingleton<IXmlSigner, XmlSigner>();
        services.AddSingleton<IZipPackager, ZipPackager>();
        services.AddSingleton<ICdrParser, CdrParser>();
        services.AddSingleton<IPdfRenderer, PdfRenderer>();

        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.AddSingleton<ICertificateLoader, CertificateLoader>();
        services.AddSingleton<IApiKeyFactory, ApiKeyFactory>();
        services.AddSingleton<ITokenIssuer, TokenIssuer>();

        var timeout = configuration.GetValue($"{SunatOptions.Section}:{nameof(SunatOptions.TimeoutSeconds)}", 30);
        services.AddSunatHttpClients(TimeSpan.FromSeconds(timeout));
        services.AddSingleton<ISunatSoapClient, SunatSoapClient>();

        services.AddSingleton<IWebhookUrlValidator, WebhookUrlValidator>();
        services.AddHttpClient(WebhookDispatcher.ClientName, c => c.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(p =>
                WebhookHttpHandler.Create(isDevelopment && p.GetRequiredService<IOptions<WebhookOptions>>().Value.AllowInsecureTargets));
        services.AddSingleton<WebhookDispatcher>();

        // First, so unusable fonts stop the start before any work is picked up
        services.AddHostedService<PdfFontCheck>();
        services.AddHostedService<SubmissionWorker>();
        services.AddHostedService<WebhookDispatcherWorker>();
        services.AddHostedService<SecretReencryptionService>();
        return services;
    }
}
