using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Documents;

public sealed class GetDocumentFileQueryHandler(IApplicationDbContext db, IDocumentStore store)
    : IRequestHandler<GetDocumentFileQuery, Result<FileDownload>>
{
    public async Task<Result<FileDownload>> Handle(GetDocumentFileQuery request, CancellationToken cancellationToken)
    {
        if (!await db.Documents.AnyAsync(d => d.Id == request.Id, cancellationToken))
        {
            return DocumentErrors.NotFound;
        }

        var file = await store.GetAsync(FileOwner.Document(request.Id), request.Kind, cancellationToken);
        if (file is null)
        {
            return request.Kind == FileKind.Cdr ? DocumentErrors.CdrNotAvailable : DocumentErrors.NotFound;
        }

        return new FileDownload(file.FileName, request.Kind == FileKind.Xml ? "application/xml; charset=utf-8" : "application/zip", file.Content);
    }
}
