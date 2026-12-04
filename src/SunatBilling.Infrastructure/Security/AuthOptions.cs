namespace SunatBilling.Infrastructure.Security;

public sealed class AuthOptions
{
    public const string Section = "Auth";

    public string PlatformKey { get; set; } = string.Empty;
    public string JwtSigningKey { get; set; } = string.Empty;
    public string JwtIssuer { get; set; } = "sunat-billing-api";
    public string JwtAudience { get; set; } = "sunat-billing-api";
    public int JwtLifetimeMinutes { get; set; } = 15;

    public bool IsValid() => PlatformKey.Length >= 32 && JwtSigningKey.Length >= 32 && JwtLifetimeMinutes is > 0 and <= 60;
}
