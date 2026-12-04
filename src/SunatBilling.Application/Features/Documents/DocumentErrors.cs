namespace SunatBilling.Application.Features.Documents;

public static class DocumentErrors
{
    public static readonly Error PdfFormatInvalid = Error.Validation("Document.Pdf.Format.Invalid", "The format must be a4, ticket80 or ticket58.");
    public static readonly Error NotFound = Error.NotFound("Document.NotFound", "The document does not exist.");
    public static readonly Error CdrNotAvailable = Error.NotFound("Document.Cdr.NotAvailable", "There is no CDR for this document yet.");
    public static readonly Error AffectedNotAccepted = Error.Conflict("Document.Affected.NotAccepted", "The affected document is not accepted.");
}
