using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SunatBilling.Infrastructure.Persistence;

namespace SunatBilling.Infrastructure.Workers;

// After a master key rotation, rewrites at startup every secret still using an older key
public sealed partial class SecretReencryptionService(
    IServiceScopeFactory scopes,
    IDatabaseErrorInspector errors,
    ILogger<SecretReencryptionService> logger) : BackgroundService
{
    private static readonly TimeSpan ExpiryWarning = TimeSpan.FromDays(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            List<Guid> tenantIds;
            await using (var scope = scopes.CreateAsyncScope())
            {
                tenantIds = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
                    .Tenants.Select(t => t.Id).ToListAsync(stoppingToken);
            }

            foreach (var tenantId in tenantIds)
            {
                await ProcessTenantAsync(tenantId, stoppingToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(logger, errors.Describe(ex));
        }
    }

    private async Task ProcessTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<ISecretProtector>();
        var active = protector.ActiveKeyId;

        ProtectedSecret Rotate(byte[] cipher, byte[] nonce, byte[] tag, string keyId, SecretPurpose purpose)
        {
            var plain = protector.Unprotect(new ProtectedSecret(cipher, nonce, tag, keyId), tenantId, purpose);
            try
            {
                return protector.Protect(plain, tenantId, purpose);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }

        foreach (var row in await db.TenantCredentials.Where(c => c.KeyId != active).ToListAsync(cancellationToken))
        {
            var secret = Rotate(row.SolPasswordCipher, row.Nonce, row.Tag, row.KeyId, SecretPurpose.SolPassword);
            (row.SolPasswordCipher, row.Nonce, row.Tag, row.KeyId) = (secret.Cipher, secret.Nonce, secret.Tag, secret.KeyId);
        }

        foreach (var row in await db.TenantCertificates.Where(c => c.KeyId != active).ToListAsync(cancellationToken))
        {
            var pfx = Rotate(row.PfxCipher, row.PfxNonce, row.PfxTag, row.KeyId, SecretPurpose.CertificatePfx);
            var password = Rotate(row.PasswordCipher, row.PasswordNonce, row.PasswordTag, row.KeyId, SecretPurpose.CertificatePassword);
            (row.PfxCipher, row.PfxNonce, row.PfxTag) = (pfx.Cipher, pfx.Nonce, pfx.Tag);
            (row.PasswordCipher, row.PasswordNonce, row.PasswordTag, row.KeyId) = (password.Cipher, password.Nonce, password.Tag, password.KeyId);
        }

        foreach (var row in await db.WebhookEndpoints.Where(c => c.KeyId != active).ToListAsync(cancellationToken))
        {
            var secret = Rotate(row.SecretCipher, row.Nonce, row.Tag, row.KeyId, SecretPurpose.WebhookSecret);
            (row.SecretCipher, row.Nonce, row.Tag, row.KeyId) = (secret.Cipher, secret.Nonce, secret.Tag, secret.KeyId);
        }

        await db.SaveChangesAsync(cancellationToken);

        var limit = DateTime.UtcNow.Add(ExpiryWarning);
        if (await db.TenantCertificates.AnyAsync(c => c.IsActive && c.NotAfter < limit, cancellationToken))
        {
            LogExpiring(logger, tenantId);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Secret re-encryption failed: {Failure}")]
    private static partial void LogFailure(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The certificate of tenant {TenantId} expires in less than 30 days")]
    private static partial void LogExpiring(ILogger logger, Guid tenantId);
}
