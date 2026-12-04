using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Voids;

public sealed class GetVoidBatchQueryHandler(IDocumentReadRepository reads, ITenantContext tenantContext)
    : IRequestHandler<GetVoidBatchQuery, Result<VoidBatchDto>>
{
    public async Task<Result<VoidBatchDto>> Handle(GetVoidBatchQuery request, CancellationToken cancellationToken)
    {
        var batch = await reads.GetVoidBatchAsync(tenantContext.TenantId, request.Id, cancellationToken);
        return batch is null ? Error.NotFound("Void.NotFound", "The void batch does not exist.") : batch;
    }
}
