namespace SunatBilling.Domain.Documents;

public sealed record NoteInfo(string AffectedDocumentType, string AffectedSeries, int AffectedNumber, string ReasonCode, string Reason);
