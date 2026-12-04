namespace SunatBilling.Application.Abstractions;

public interface ITransactionLock
{
    // Serializes callers of the same tenant and resource until the open transaction ends
    Task AcquireAsync(Guid tenantId, string resource, CancellationToken cancellationToken);
}
