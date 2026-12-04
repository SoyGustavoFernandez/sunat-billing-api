namespace SunatBilling.Application.Features.Documents;

public sealed class IssueCreditNoteCommandHandler(NoteIssuer notes) : IRequestHandler<IssueCreditNoteCommand, Result<IssueDocumentResult>>
{
    public Task<Result<IssueDocumentResult>> Handle(IssueCreditNoteCommand request, CancellationToken cancellationToken) =>
        notes.IssueAsync(request, DocumentTypes.CreditNote, cancellationToken);
}
