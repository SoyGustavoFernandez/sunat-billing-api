namespace SunatBilling.Application.Features.Documents;

public sealed class IssueDebitNoteCommandHandler(NoteIssuer notes) : IRequestHandler<IssueDebitNoteCommand, Result<IssueDocumentResult>>
{
    public Task<Result<IssueDocumentResult>> Handle(IssueDebitNoteCommand request, CancellationToken cancellationToken) =>
        notes.IssueAsync(request, DocumentTypes.DebitNote, cancellationToken);
}
