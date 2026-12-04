namespace SunatBilling.Infrastructure.Security;

public sealed class EncryptionOptions
{
    public const string Section = "Encryption";

    public string ActiveKeyId { get; set; } = string.Empty;

    // Key id to 32 byte key in base64, from environment variables or Azure Key Vault
    public Dictionary<string, string> Keys { get; set; } = [];

    public bool IsValid()
    {
        var buffer = new byte[64];
        return Keys.ContainsKey(ActiveKeyId) && ActiveKeyId.Length <= 20
            && Keys.Values.All(v => Convert.TryFromBase64String(v, buffer, out var length) && length == 32);
    }
}
