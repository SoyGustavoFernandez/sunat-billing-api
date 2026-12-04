using System.Security.Cryptography.X509Certificates;

namespace SunatBilling.Application.Abstractions;

public interface ICertificateLoader
{
    // Rejects wrong passwords, keys that can not sign and certificates out of their validity
    Result<CertificateInfo> Inspect(byte[] pfx, string password);

    // The key and validity checks of Inspect, for a certificate already loaded
    Result CheckUsable(X509Certificate2 certificate);

    X509Certificate2 Load(byte[] pfx, string password);
}
