namespace SunatBilling.WebApi.Infrastructure;

public sealed class RateLimitSettings
{
    public const string Section = "RateLimiting";

    public int TenantPerMinute { get; set; } = 300;
    public int TokenPerMinute { get; set; } = 10;
    public int RegistrationPerMinute { get; set; } = 5;
    public int AuthFailuresPerMinute { get; set; } = 20;
}
