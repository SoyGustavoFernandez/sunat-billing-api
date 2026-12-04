namespace SunatBilling.Domain.Entities;

public sealed class TenantCredential : ITenantOwned
{
    public Guid TenantId { get; set; }
    public required string SolUser { get; set; }
    public required byte[] SolPasswordCipher { get; set; }
    public required byte[] Nonce { get; set; }
    public required byte[] Tag { get; set; }
    public required string KeyId { get; set; }
    public DateTime UpdatedAt { get; set; }
}
