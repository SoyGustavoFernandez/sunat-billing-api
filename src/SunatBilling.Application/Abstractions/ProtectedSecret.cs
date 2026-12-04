namespace SunatBilling.Application.Abstractions;

public sealed record ProtectedSecret(byte[] Cipher, byte[] Nonce, byte[] Tag, string KeyId);
