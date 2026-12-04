using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace SunatBilling.WebApi.Infrastructure;

// Blocks an address that keeps failing authentication, counted per instance
public sealed class AuthFailureThrottle(RequestDelegate next, IOptions<RateLimitSettings> settings, TimeProvider time)
{
    private readonly ConcurrentDictionary<string, (long Minute, int Count)> _failures = new();

    public async Task InvokeAsync(HttpContext context)
    {
        var address = RateLimitingSetup.Address(context);
        var minute = time.GetUtcNow().ToUnixTimeSeconds() / 60;
        if (_failures.TryGetValue(address, out var entry) && entry.Minute == minute && entry.Count >= settings.Value.AuthFailuresPerMinute)
        {
            context.Response.Headers.RetryAfter = "60";
            await Problems.WriteAsync(context, StatusCodes.Status429TooManyRequests, "Request.RateLimited", "Too many failed attempts.");
            return;
        }

        await next(context);

        if (context.Response.StatusCode == StatusCodes.Status401Unauthorized)
        {
            if (_failures.Count > 10_000)
            {
                _failures.Clear();
            }

            _failures.AddOrUpdate(address, (minute, 1), (_, old) => old.Minute == minute ? (minute, old.Count + 1) : (minute, 1));
        }
    }
}
