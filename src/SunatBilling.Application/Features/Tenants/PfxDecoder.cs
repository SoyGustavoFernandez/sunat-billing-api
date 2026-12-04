namespace SunatBilling.Application.Features.Tenants;

public static class PfxDecoder
{
    public const int MaxBytes = 64 * 1024;

    public static Result<byte[]> Decode(string base64)
    {
        var buffer = new byte[MaxBytes];
        return Convert.TryFromBase64String(base64, buffer, out var written)
            ? buffer[..written]
            : Error.Validation("Tenant.Certificate.Invalid", "The certificate is not a valid base64 PFX of at most 64 KB.");
    }
}
