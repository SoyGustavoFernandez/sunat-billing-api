using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using SunatBilling.WebApi.Authentication;

namespace SunatBilling.WebApi.Infrastructure;

public static class RateLimitingSetup
{
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RateLimitSettings>(configuration.GetSection(RateLimitSettings.Section));
        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var tenant = context.User.FindFirst(AuthSchemes.TenantClaim)?.Value;
                return tenant is null
                    ? RateLimitPartition.GetNoLimiter("anonymous")
                    : Window(tenant, Settings(context).TenantPerMinute);
            });
            options.AddPolicy(RateLimitPolicies.Token, c => Window($"token:{Address(c)}", Settings(c).TokenPerMinute));
            options.AddPolicy(RateLimitPolicies.Registration, c => Window($"registration:{Address(c)}", Settings(c).RegistrationPerMinute));
            options.OnRejected = async (context, _) =>
            {
                var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? (int)retry.TotalSeconds : 60;
                context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                await Problems.WriteAsync(context.HttpContext, StatusCodes.Status429TooManyRequests, "Request.RateLimited", "Too many requests.");
            };
        });
        return services;
    }

    public static string Address(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static RateLimitSettings Settings(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptions<RateLimitSettings>>().Value;

    private static RateLimitPartition<string> Window(string key, int perMinute) => RateLimitPartition.GetFixedWindowLimiter(
        key, _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
}
