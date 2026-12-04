using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace SunatBilling.Infrastructure.Security;

// Format: sbk_<8 char prefix>_<32 random bytes in base64url>
public sealed class ApiKeyFactory : IApiKeyFactory
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    private const string Scheme = "sbk_";
    private const int PrefixLength = 8;

    public GeneratedApiKey Create()
    {
        var prefix = RandomNumberGenerator.GetString(Alphabet, PrefixLength);
        var plain = $"{Scheme}{prefix}_{Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))}";
        return new GeneratedApiKey(plain, prefix, Hash(plain));
    }

    public static byte[] Hash(string apiKey) => SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));

    public static string? PrefixOf(string apiKey) =>
        apiKey.Length > Scheme.Length + PrefixLength + 1 && apiKey.Length <= 128
        && apiKey.StartsWith(Scheme, StringComparison.Ordinal) && apiKey[Scheme.Length + PrefixLength] == '_'
            ? apiKey.Substring(Scheme.Length, PrefixLength)
            : null;
}
