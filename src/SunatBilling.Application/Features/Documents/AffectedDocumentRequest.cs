namespace SunatBilling.Application.Features.Documents;

public sealed record AffectedDocumentRequest(string DocumentType, string Series, int Number);
