namespace SunatBilling.Application.Features.Documents;

// Replayed is true when nothing new was created
public sealed record IssueDocumentResult(DocumentDto Document, bool Replayed);
