namespace SunatBilling.Domain.Entities;

// Every implementer gets a global query filter and a write guard
public interface ITenantOwned
{
    Guid TenantId { get; }
}
