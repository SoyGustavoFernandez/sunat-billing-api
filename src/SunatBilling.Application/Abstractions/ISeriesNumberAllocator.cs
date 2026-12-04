namespace SunatBilling.Application.Abstractions;

public interface ISeriesNumberAllocator
{
    // Must run inside the caller transaction so a rollback releases the number
    Task<int> AllocateAsync(Guid tenantId, string documentType, string series, int? requested, CancellationToken cancellationToken);

    // Serializes concurrent notes and voids over the same document until the transaction ends
    Task LockDocumentAsync(Guid tenantId, Guid documentId, CancellationToken cancellationToken);
}
