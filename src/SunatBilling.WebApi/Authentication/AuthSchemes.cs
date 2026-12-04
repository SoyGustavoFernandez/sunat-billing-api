namespace SunatBilling.WebApi.Authentication;

public static class AuthSchemes
{
    // Forwards to ApiKey or Bearer depending on the request headers
    public const string Tenant = "Tenant";
    public const string ApiKey = "ApiKey";
    public const string Bearer = "Bearer";
    public const string PlatformKey = "PlatformKey";

    public const string ApiKeyHeader = "X-Api-Key";
    public const string PlatformKeyHeader = "X-Platform-Key";

    public const string TenantClaim = "tid";
    public const string ApiKeyClaim = "sub";
    public const string PlatformClaim = "platform";
}
