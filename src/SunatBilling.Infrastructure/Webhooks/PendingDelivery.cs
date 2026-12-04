namespace SunatBilling.Infrastructure.Webhooks;

internal sealed class PendingDelivery
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Payload { get; set; } = string.Empty;
    public int AttemptCount { get; set; }
    public string Url { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public byte[] SecretCipher { get; set; } = [];
    public byte[] Nonce { get; set; } = [];
    public byte[] Tag { get; set; } = [];
    public string KeyId { get; set; } = string.Empty;
}
