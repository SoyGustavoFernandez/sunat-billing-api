namespace SunatBilling.Application.Abstractions;

public interface ISecretProtector
{
    string ActiveKeyId { get; }
    ProtectedSecret Protect(ReadOnlySpan<byte> plaintext, Guid tenantId, SecretPurpose purpose);
    byte[] Unprotect(ProtectedSecret secret, Guid tenantId, SecretPurpose purpose);
}
