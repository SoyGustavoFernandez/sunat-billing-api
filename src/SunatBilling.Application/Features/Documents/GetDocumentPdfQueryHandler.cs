using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Options;
using SunatBilling.Domain.Sunat;

namespace SunatBilling.Application.Features.Documents;

public sealed class GetDocumentPdfQueryHandler(
    IApplicationDbContext db, ITenantContext tenantContext, IPdfRenderer pdf, IOptions<SunatOptions> sunatOptions)
    : IRequestHandler<GetDocumentPdfQuery, Result<FileDownload>>
{
    public async Task<Result<FileDownload>> Handle(GetDocumentPdfQuery request, CancellationToken cancellationToken)
    {
        if (PdfFormats.Parse(request.Format) is not { } format)
        {
            return DocumentErrors.PdfFormatInvalid;
        }

        var document = await db.Documents.AsNoTracking().SingleOrDefaultAsync(d => d.Id == request.Id, cancellationToken);
        if (document is null)
        {
            return DocumentErrors.NotFound;
        }

        var tenantId = tenantContext.TenantId;
        var tenant = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenantId, cancellationToken);
        var issuer = Issuer.From(tenant);
        var content = Json.Deserialize<DocumentContent>(document.PayloadJson);
        var qr = QrContent.Build(issuer.Ruc, content, document.DigestValue);
        // Rejected, voided and expired documents are final, the rest may still be or become valid
        const string Invalid = "SIN VALIDEZ TRIBUTARIA";
        const string Unconfirmed = "AÚN SIN CONSTANCIA DE SUNAT";
        var (mark, detail) = document.Status switch
        {
            DocumentStatus.Accepted => (null, Invalid),
            DocumentStatus.Rejected => ("RECHAZADO", Invalid),
            DocumentStatus.Voided => ("ANULADO", Invalid),
            DocumentStatus.Voiding => ("ANULACIÓN EN TRÁMITE", "VIGENTE MIENTRAS SUNAT NO LA ACEPTE"),
            DocumentStatus.Error when document.ErrorCategory == ErrorCategory.Expired => ("NO VALIDADO POR SUNAT", Invalid),
            DocumentStatus.Error => ("NO VALIDADO POR SUNAT", Unconfirmed),
            _ => ("PENDIENTE DE VALIDACIÓN", Unconfirmed)
        };
        var printable = new PrintableDocument(
            content, issuer, document.DigestValue, qr, mark, !sunatOptions.Value.IsProductionEndpoint, detail, tenant.ConsultationUrl);
        var name = SunatFileNames.Document(issuer.Ruc, content.DocumentType, content.Series, content.Number) + ".pdf";
        return new FileDownload(name, "application/pdf", pdf.Render(printable, format));
    }
}
