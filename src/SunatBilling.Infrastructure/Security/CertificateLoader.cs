using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SunatBilling.Infrastructure.Security;

public sealed class CertificateLoader(TimeProvider time) : ICertificateLoader
{
    private const int MinimumKeyBits = 2048;

    public Result<CertificateInfo> Inspect(byte[] pfx, string password)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = Load(pfx, password);
        }
        catch (CryptographicException ex)
        {
            return ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase)
                ? Error.Validation("Tenant.Certificate.WrongPassword", "The certificate password is wrong.")
                : Error.Validation("Tenant.Certificate.Invalid", "The file is not a valid PFX.");
        }

        using (certificate)
        {
            var usable = CheckUsable(certificate);
            return usable.IsFailure
                ? usable.Error
                : new CertificateInfo(
                    certificate.Thumbprint, certificate.Subject, certificate.NotBefore.ToUniversalTime(), certificate.NotAfter.ToUniversalTime())
                {
                    SubjectRucs = CertificateSubject.Rucs(certificate.SubjectName)
                };
        }
    }

    // Applied when the certificate is stored and again every time it is about to sign
    public Result CheckUsable(X509Certificate2 certificate)
    {
        if (!CanSign(certificate))
        {
            return Result.Failure(Error.Validation(
                "Tenant.Certificate.Invalid", "An RSA private key of at least 2048 bits that is allowed to sign is required."));
        }

        var now = time.GetUtcNow().UtcDateTime;
        return certificate.NotBefore.ToUniversalTime() > now || certificate.NotAfter.ToUniversalTime() <= now
            ? Result.Failure(Error.Validation("Tenant.Certificate.Expired", "The certificate is out of its validity period."))
            : Result.Success();
    }

    // A trial signature proves the private key works, not only that the file carries one
    private static bool CanSign(X509Certificate2 certificate)
    {
        var usage = certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault()?.KeyUsages;
        if (usage is { } flags && (flags & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) == 0)
        {
            return false;
        }

        try
        {
            using var key = certificate.GetRSAPrivateKey();
            using var publicKey = certificate.GetRSAPublicKey();
            if (key is null || publicKey is null || key.KeySize < MinimumKeyBits)
            {
                return false;
            }

            var probe = "sunat-billing"u8.ToArray();
            var signature = key.SignData(probe, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return publicKey.VerifyData(probe, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    // The key stays in memory, it is never written to a key store on disk
    public X509Certificate2 Load(byte[] pfx, string password) =>
        X509CertificateLoader.LoadPkcs12(pfx, password, X509KeyStorageFlags.EphemeralKeySet);
}
