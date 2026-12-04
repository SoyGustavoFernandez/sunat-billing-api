using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SunatBilling.Infrastructure.Webhooks;

// Header value: t=<unix seconds>,v1=<hex HMAC-SHA256(secret, t + "." + body)>
public static class WebhookSignature
{
    public static string Create(byte[] secret, long timestamp, string body)
    {
        var data = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{timestamp}.{body}"));
        var mac = Convert.ToHexStringLower(HMACSHA256.HashData(secret, data));
        return string.Create(CultureInfo.InvariantCulture, $"t={timestamp},v1={mac}");
    }
}
