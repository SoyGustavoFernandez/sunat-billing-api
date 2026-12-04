using SunatBilling.Domain.Common;
using SunatBilling.Domain.Enums;

namespace SunatBilling.Domain.Entities;

public sealed class VoidBatch : SubmissionItem
{
    public VoidBatchKind Kind { get; set; }
    public required string Identifier { get; set; }
    public DateOnly ReferenceDate { get; set; }
    public string? Ticket { get; private set; }
    public DateTime? TicketReceivedAt { get; private set; }
    public VoidBatchStatus Status { get; private set; } = VoidBatchStatus.Pending;

    // False once the batch failed, so the same externalId can create a new one
    public bool IsActive { get; private set; } = true;
    public List<VoidBatchItem> Items { get; set; } = [];

    public void Claim(Guid lockId, DateTime utcNow, TimeSpan lease)
    {
        if (Status != VoidBatchStatus.AwaitingTicket)
        {
            Status = VoidBatchStatus.Sending;
        }

        Lock(lockId, utcNow, lease);
    }

    public Result MarkTicket(string ticket, DateTime utcNow, DateTime nextAttemptAt) =>
        Transition(VoidBatchStatus.AwaitingTicket, () =>
        {
            Ticket = ticket;
            TicketReceivedAt = utcNow;
            AttemptCount = 0;
            Release(nextAttemptAt);
        }, VoidBatchStatus.Sending, VoidBatchStatus.Pending);

    public Result MarkRetry(string? code, string? description, DateTime nextAttemptAt)
    {
        var target = Ticket is null ? VoidBatchStatus.Pending : VoidBatchStatus.AwaitingTicket;
        return Transition(target, () =>
        {
            SetResponse(code, description, null);
            Release(nextAttemptAt);
        }, VoidBatchStatus.Sending, VoidBatchStatus.Pending, VoidBatchStatus.AwaitingTicket);
    }

    public Result MarkAccepted(string code, string? description, string? notesJson) =>
        Finish(VoidBatchStatus.Accepted, null, code, description, notesJson);

    public Result MarkRejected(string code, string? description, string? notesJson) =>
        Finish(VoidBatchStatus.Rejected, null, code, description, notesJson);

    public Result MarkError(ErrorCategory category, string? code, string? description) =>
        Finish(VoidBatchStatus.Error, category, code, description, null);

    public Result MarkNeedsReview(ErrorCategory category, string? code, string? description) =>
        Finish(VoidBatchStatus.NeedsReview, category, code, description, null);

    private Result Finish(VoidBatchStatus target, ErrorCategory? category, string? code, string? description, string? notesJson) =>
        Transition(target, () =>
        {
            SetResponse(code, description, notesJson);
            SetError(category);
            IsActive = target is not (VoidBatchStatus.Rejected or VoidBatchStatus.Error);
            foreach (var item in Items)
            {
                item.IsActive = IsActive;
            }

            Release(null);
        }, VoidBatchStatus.Sending, VoidBatchStatus.Pending, VoidBatchStatus.AwaitingTicket);

    private Result Transition(VoidBatchStatus target, Action apply, params VoidBatchStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            return Result.Failure(Error.Conflict("Void.Status.InvalidTransition", $"Cannot move from {Status} to {target}."));
        }

        Status = target;
        apply();
        return Result.Success();
    }
}
