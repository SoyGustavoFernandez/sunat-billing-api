namespace SunatBilling.Infrastructure.Security;

// Empty until a credential or a claimed work item sets it, so queries return nothing by default
public sealed class TenantContext : ITenantContext
{
    public Guid TenantId { get; private set; }

    public void SetTenant(Guid tenantId) => TenantId = tenantId;
}
