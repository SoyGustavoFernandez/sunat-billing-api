namespace SunatBilling.Domain.Entities;

public sealed class TenantCertificate : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required byte[] PfxCipher { get; set; }
    public required byte[] PfxNonce { get; set; }
    public required byte[] PfxTag { get; set; }
    public required byte[] PasswordCipher { get; set; }
    public required byte[] PasswordNonce { get; set; }
    public required byte[] PasswordTag { get; set; }
    public required string KeyId { get; set; }
    public required string Thumbprint { get; set; }
    public required string Subject { get; set; }
    public DateTime NotBefore { get; set; }
    public DateTime NotAfter { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}
