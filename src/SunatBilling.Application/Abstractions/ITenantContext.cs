namespace SunatBilling.Application.Abstractions;

// The tenant always comes from the credential or the claimed work item, never from the request
public interface ITenantContext
{
    Guid TenantId { get; }
    void SetTenant(Guid tenantId);
}
