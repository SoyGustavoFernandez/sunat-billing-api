using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Documents;

public sealed class GetDocumentQueryHandler(IDocumentReadRepository reads, ITenantContext tenantContext)
    : IRequestHandler<GetDocumentQuery, Result<DocumentDto>>
{
    public async Task<Result<DocumentDto>> Handle(GetDocumentQuery request, CancellationToken cancellationToken)
    {
        var document = await reads.GetDocumentAsync(tenantContext.TenantId, request.Id, cancellationToken);
        return document is null ? DocumentErrors.NotFound : document;
    }
}
