using Microsoft.EntityFrameworkCore;
using SunatBilling.Application.Abstractions;

namespace SunatBilling.WebApi.Authentication;

public static class TenantAccess
{
    // Sets the tenant of the request only when the key is live and the tenant active
    public static async Task<bool> TryEnterAsync(IServiceProvider services, Guid tenantId, Guid apiKeyId, CancellationToken cancellationToken)
    {
        services.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = services.GetRequiredService<IApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var key = await db.ApiKeys.AsNoTracking().SingleOrDefaultAsync(k => k.Id == apiKeyId, cancellationToken);
        var allowed = key is not null && key.IsUsable(now)
            && await db.Tenants.AnyAsync(t => t.Id == tenantId && t.IsActive, cancellationToken);
        if (!allowed)
        {
            services.GetRequiredService<ITenantContext>().SetTenant(Guid.Empty);
        }

        return allowed;
    }
}
