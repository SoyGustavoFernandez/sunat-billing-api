namespace SunatBilling.Application.Features.Documents;

public sealed record AffectedDocumentDto(Guid Id, string DocumentType, string Series, int Number);
