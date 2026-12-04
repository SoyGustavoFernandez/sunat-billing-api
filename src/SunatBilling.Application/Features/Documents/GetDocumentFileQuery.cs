namespace SunatBilling.Application.Features.Documents;

public sealed record GetDocumentFileQuery(Guid Id, FileKind Kind) : IRequest<Result<FileDownload>>;
