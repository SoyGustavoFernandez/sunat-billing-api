namespace SunatBilling.Application.Features.Documents;

public sealed record GetDocumentQuery(Guid Id) : IRequest<Result<DocumentDto>>;
