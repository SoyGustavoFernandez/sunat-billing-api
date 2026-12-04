namespace SunatBilling.Application.Features.Documents;

public sealed record GetDocumentPdfQuery(Guid Id, string? Format = null) : IRequest<Result<FileDownload>>;
