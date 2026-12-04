namespace SunatBilling.Application.Services;

public sealed record DocumentDraft(
    string ExternalId,
    byte[] RequestHash,
    int? RequestedNumber,
    DocumentContent Content,
    Guid? AffectedDocumentId,
    Error? Refusal = null);
