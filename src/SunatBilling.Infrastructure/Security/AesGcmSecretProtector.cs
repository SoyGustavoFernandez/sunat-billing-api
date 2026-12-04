using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace SunatBilling.Infrastructure.Security;

// AES-256-GCM with tenant and purpose as associated data, so a cipher can not be moved around
public sealed class AesGcmSecretProtector(IOptions<EncryptionOptions> options) : ISecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public string ActiveKeyId => options.Value.ActiveKeyId;

    public ProtectedSecret Protect(ReadOnlySpan<byte> plaintext, Guid tenantId, SecretPurpose purpose)
    {
        var keyId = options.Value.ActiveKeyId;
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(Key(keyId), TagSize);
        aes.Encrypt(nonce, plaintext, cipher, tag, Associated(tenantId, purpose));
        return new ProtectedSecret(cipher, nonce, tag, keyId);
    }

    public byte[] Unprotect(ProtectedSecret secret, Guid tenantId, SecretPurpose purpose)
    {
        var plaintext = new byte[secret.Cipher.Length];
        using var aes = new AesGcm(Key(secret.KeyId), TagSize);
        aes.Decrypt(secret.Nonce, secret.Cipher, secret.Tag, plaintext, Associated(tenantId, purpose));
        return plaintext;
    }

    private static byte[] Associated(Guid tenantId, SecretPurpose purpose) => Encoding.UTF8.GetBytes($"{tenantId:D}|{purpose}");

    private byte[] Key(string keyId) =>
        options.Value.Keys.TryGetValue(keyId, out var value)
            ? Convert.FromBase64String(value)
            : throw new CryptographicException($"Master key '{keyId}' is not configured.");
}
