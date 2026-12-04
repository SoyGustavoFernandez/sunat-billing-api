using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Services;

// Decrypts tenant secrets right before use and wipes the buffers
public class TenantSecrets(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    ISecretProtector protector,
    ICertificateLoader certificates,
    TimeProvider time)
{
    public async Task<SolCredentials> GetSolCredentialsAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        var ruc = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.Ruc).SingleAsync(cancellationToken);
        var row = await db.TenantCredentials.AsNoTracking().SingleAsync(c => c.TenantId == tenantId, cancellationToken);
        var password = protector.Unprotect(new ProtectedSecret(row.SolPasswordCipher, row.Nonce, row.Tag, row.KeyId), tenantId, SecretPurpose.SolPassword);
        try
        {
            return new SolCredentials(ruc + row.SolUser, Encoding.UTF8.GetString(password));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
    }

    public async Task<Result<X509Certificate2>> LoadCertificateAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        var row = await db.TenantCertificates.AsNoTracking()
            .SingleOrDefaultAsync(c => c.TenantId == tenantId && c.IsActive, cancellationToken);
        var unusable = Error.Unprocessable(
            "Tenant.Certificate.Unusable", "The active certificate is missing, can not sign or is out of its validity period.");
        var now = time.UtcNow();
        if (row is null || row.NotAfter <= now || row.NotBefore > now)
        {
            return unusable;
        }

        var pfx = protector.Unprotect(new ProtectedSecret(row.PfxCipher, row.PfxNonce, row.PfxTag, row.KeyId), tenantId, SecretPurpose.CertificatePfx);
        var password = protector.Unprotect(
            new ProtectedSecret(row.PasswordCipher, row.PasswordNonce, row.PasswordTag, row.KeyId), tenantId, SecretPurpose.CertificatePassword);
        try
        {
            // The stored dates are checked above, the file itself is what signs
            var certificate = certificates.Load(pfx, Encoding.UTF8.GetString(password));
            if (certificates.CheckUsable(certificate).IsFailure)
            {
                certificate.Dispose();
                return unusable;
            }

            return certificate;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
            CryptographicOperations.ZeroMemory(password);
        }
    }

    public TenantCredential CreateCredential(Guid tenantId, string user, string password)
    {
        var secret = Protect(password, tenantId, SecretPurpose.SolPassword);
        return new TenantCredential
        {
            TenantId = tenantId,
            SolUser = user,
            SolPasswordCipher = secret.Cipher,
            Nonce = secret.Nonce,
            Tag = secret.Tag,
            KeyId = secret.KeyId,
            UpdatedAt = time.UtcNow()
        };
    }

    public TenantCertificate CreateCertificate(Guid tenantId, byte[] pfx, string password, CertificateInfo info)
    {
        var protectedPfx = protector.Protect(pfx, tenantId, SecretPurpose.CertificatePfx);
        var protectedPassword = Protect(password, tenantId, SecretPurpose.CertificatePassword);
        return new TenantCertificate
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            PfxCipher = protectedPfx.Cipher,
            PfxNonce = protectedPfx.Nonce,
            PfxTag = protectedPfx.Tag,
            PasswordCipher = protectedPassword.Cipher,
            PasswordNonce = protectedPassword.Nonce,
            PasswordTag = protectedPassword.Tag,
            KeyId = protectedPfx.KeyId,
            Thumbprint = info.Thumbprint,
            Subject = info.Subject.Length > 300 ? info.Subject[..300] : info.Subject,
            NotBefore = info.NotBefore,
            NotAfter = info.NotAfter,
            IsActive = true,
            CreatedAt = time.UtcNow()
        };
    }

    private ProtectedSecret Protect(string value, Guid tenantId, SecretPurpose purpose)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        try
        {
            return protector.Protect(bytes, tenantId, purpose);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
