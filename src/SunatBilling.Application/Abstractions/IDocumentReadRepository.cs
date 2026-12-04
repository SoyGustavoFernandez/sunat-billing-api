using SunatBilling.Application.Features.Documents;
using SunatBilling.Application.Features.Voids;

namespace SunatBilling.Application.Abstractions;

// Read side, implemented with Dapper and always filtered by tenant
public interface IDocumentReadRepository
{
    Task<DocumentDto?> GetDocumentAsync(Guid tenantId, Guid documentId, CancellationToken cancellationToken);
    Task<VoidBatchDto?> GetVoidBatchAsync(Guid tenantId, Guid batchId, CancellationToken cancellationToken);
}
