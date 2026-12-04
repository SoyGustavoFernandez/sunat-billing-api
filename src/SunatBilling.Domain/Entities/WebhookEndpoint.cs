namespace SunatBilling.Domain.Entities;

public sealed class WebhookEndpoint : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string Url { get; set; }
    public required byte[] SecretCipher { get; set; }
    public required byte[] Nonce { get; set; }
    public required byte[] Tag { get; set; }
    public required string KeyId { get; set; }
    public required string EventsCsv { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}
