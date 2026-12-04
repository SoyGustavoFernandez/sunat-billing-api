using SunatBilling.Domain.Common;
using SunatBilling.Domain.Enums;

namespace SunatBilling.Domain.Entities;

public sealed class Document : SubmissionItem
{
    public required string DocumentType { get; set; }
    public required string Series { get; set; }
    public int Number { get; set; }
    public TimeOnly IssueTime { get; set; }
    public required string Currency { get; set; }
    public required string CustomerDocType { get; set; }
    public required string CustomerDocNumber { get; set; }
    public required string CustomerName { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal ExemptAmount { get; set; }
    public decimal UnaffectedAmount { get; set; }
    public decimal FreeAmount { get; set; }
    public decimal IgvAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public Guid? AffectedDocumentId { get; set; }
    public string? NoteReasonCode { get; set; }
    public required string PayloadJson { get; set; }
    public required string DigestValue { get; set; }
    public DocumentStatus Status { get; private set; } = DocumentStatus.Pending;
    public DateTime? AcceptedAt { get; private set; }

    public void Claim(Guid lockId, DateTime utcNow, TimeSpan lease)
    {
        Status = DocumentStatus.Sending;
        Lock(lockId, utcNow, lease);
    }

    public Result MarkAccepted(string code, string? description, string? notesJson, DateTime utcNow) =>
        Transition(DocumentStatus.Accepted, () =>
        {
            SetResponse(code, description, notesJson);
            AcceptedAt = utcNow;
            ClearError();
            Release(null);
        }, DocumentStatus.Sending, DocumentStatus.Pending);

    public Result MarkRejected(string code, string? description, string? notesJson) =>
        Transition(DocumentStatus.Rejected, () =>
        {
            SetResponse(code, description, notesJson);
            ClearError();
            Release(null);
        }, DocumentStatus.Sending, DocumentStatus.Pending);

    public Result MarkRetry(string? code, string? description, DateTime nextAttemptAt) =>
        Transition(DocumentStatus.Pending, () =>
        {
            SetResponse(code, description, null);
            Release(nextAttemptAt);
        }, DocumentStatus.Sending, DocumentStatus.Pending);

    public Result MarkError(ErrorCategory category, string? code, string? description) =>
        Transition(DocumentStatus.Error, () =>
        {
            SetResponse(code, description, null);
            SetError(category);
            Release(null);
        }, DocumentStatus.Sending, DocumentStatus.Pending);

    public Result MarkNeedsReview(ErrorCategory category, string? code, string? description) =>
        Transition(DocumentStatus.NeedsReview, () =>
        {
            SetResponse(code, description, null);
            SetError(category);
            Release(null);
        }, DocumentStatus.Sending, DocumentStatus.Pending);

    // Sends the very same signed bytes again
    public Result Requeue(DateTime utcNow) =>
        Transition(DocumentStatus.Pending, () =>
        {
            ClearError();
            AttemptCount = 0;
            Release(utcNow);
        }, DocumentStatus.Error);

    public Result StartVoiding() => Transition(DocumentStatus.Voiding, () => { }, DocumentStatus.Accepted);

    public Result MarkVoided() => Transition(DocumentStatus.Voided, () => { }, DocumentStatus.Voiding);

    public Result RevertVoiding() => Transition(DocumentStatus.Accepted, () => { }, DocumentStatus.Voiding);

    private Result Transition(DocumentStatus target, Action apply, params DocumentStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            return Result.Failure(Error.Conflict("Document.Status.InvalidTransition", $"Cannot move from {Status} to {target}."));
        }

        Status = target;
        apply();
        return Result.Success();
    }
}
