using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Domain.Sunat;

namespace SunatBilling.Application.Services;

public partial class SubmissionProcessor
{
    private async Task ProcessBatchAsync(WorkItem item, CancellationToken cancellationToken)
    {
        var batch = await db.VoidBatches.Include(b => b.Items).SingleOrDefaultAsync(b => b.Id == item.Id, cancellationToken);
        if (batch is null || batch.LockId != item.LockId)
        {
            return;
        }

        var credentials = await secrets.GetSolCredentialsAsync(cancellationToken);
        if (batch.Ticket is null)
        {
            await SendBatchAsync(batch, credentials, cancellationToken);
        }
        else
        {
            await QueryTicketAsync(batch, credentials, cancellationToken);
        }

        await FinishBatchAsync(batch, cancellationToken);
    }

    private async Task SendBatchAsync(VoidBatch batch, SolCredentials credentials, CancellationToken cancellationToken)
    {
        var lastDay = batch.IssueDate.AddDays(options.Value.Deadlines.For(batch.ReferenceDate).VoidDays);
        if (time.LimaToday() > lastDay)
        {
            FailBatch(batch, ErrorCategory.Expired, batch.SunatCode, "The summary could not be sent in time.");
            return;
        }

        var zip = await store.GetAsync(FileOwner.Batch(batch.Id), FileKind.Zip, cancellationToken)
            ?? throw new InvalidOperationException("The signed package of the batch is missing.");

        var unknownBefore = batch.HasUnknownOutcome;
        batch.HasUnknownOutcome = true;
        await db.SaveChangesAsync(cancellationToken);

        var (reply, log) = await CallAsync("sendSummary", batch.AttemptCount, () => sunat.SendSummaryAsync(credentials, zip.FileName, zip.Content, cancellationToken));
        log.VoidBatchId = batch.Id;
        log.SunatCode = reply.Code;
        db.SubmissionLogs.Add(log);

        if (reply.Kind != SunatReplyKind.Unreachable || !reply.MayHaveReachedSunat)
        {
            batch.HasUnknownOutcome = unknownBefore;
        }

        var now = time.UtcNow();
        var next = now.Add(RetrySchedule.ForSubmission(batch.AttemptCount));
        if (reply.Kind == SunatReplyKind.Ticket)
        {
            batch.MarkTicket(reply.Ticket!, now, now.Add(RetrySchedule.ForTicket(1)));
            return;
        }

        if (reply.Kind != SunatReplyKind.Fault)
        {
            batch.MarkRetry(null, reply.Message, next);
            return;
        }

        switch (SunatFaultClassifier.Classify(reply.Code))
        {
            case SunatOutcome.Retry:
                batch.MarkRetry(reply.Code, reply.Message, next);
                break;
            case SunatOutcome.Rejected:
                batch.MarkRejected(reply.Code!, reply.Message, null);
                break;
            case SunatOutcome.Credentials:
                FailBatch(batch, ErrorCategory.Credentials, reply.Code, reply.Message);
                break;
            case SunatOutcome.Content:
                FailBatch(batch, ErrorCategory.Content, reply.Code, reply.Message);
                break;
            default:
                batch.MarkNeedsReview(ErrorCategory.Internal, reply.Code, reply.Message);
                break;
        }
    }

    // A batch that may already be registered can not be declared failed
    private static void FailBatch(VoidBatch batch, ErrorCategory category, string? code, string? message)
    {
        if (batch.HasUnknownOutcome)
        {
            batch.MarkNeedsReview(category, code, message);
        }
        else
        {
            batch.MarkError(category, code, message);
        }
    }

    // Once a ticket exists the batch is only queried, never sent again
    private async Task QueryTicketAsync(VoidBatch batch, SolCredentials credentials, CancellationToken cancellationToken)
    {
        var (reply, log) = await CallAsync("getStatus", batch.AttemptCount, () => sunat.GetStatusAsync(credentials, batch.Ticket!, cancellationToken));
        log.VoidBatchId = batch.Id;
        log.SunatCode = reply.Code;
        db.SubmissionLogs.Add(log);

        // An unreadable CDR falls through and is asked again until the ticket limit
        if (reply is { Kind: SunatReplyKind.Cdr, CdrZip: not null } && await TryApplyBatchCdrAsync(batch, reply.CdrZip, cancellationToken))
        {
            return;
        }

        if (reply is { Kind: SunatReplyKind.Fault, Code: "99" })
        {
            batch.MarkRejected("99", reply.Message, null);
            return;
        }

        if (time.UtcNow() - batch.TicketReceivedAt > TicketLimit || reply is { Kind: SunatReplyKind.Fault, Code: "0127" or "127" })
        {
            batch.MarkNeedsReview(ErrorCategory.Expired, reply.Code, reply.Message ?? "The ticket was never resolved.");
            return;
        }

        batch.MarkRetry(reply.Code, reply.Message, time.UtcNow().Add(RetrySchedule.ForTicket(batch.AttemptCount + 1)));
    }

    private async Task<bool> TryApplyBatchCdrAsync(VoidBatch batch, byte[] cdrZip, CancellationToken cancellationToken)
    {
        CdrResult cdr;
        try
        {
            cdr = cdrParser.Parse(cdrZip);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException)
        {
            LogUnreadableCdr(logger, ex.GetType().Name, batch.Id);
            return false;
        }

        var ruc = await db.Tenants.Where(t => t.Id == batch.TenantId).Select(t => t.Ruc).SingleAsync(cancellationToken);
        await store.SaveAsync(
            FileOwner.Batch(batch.Id), FileKind.Cdr, $"R-{SunatFileNames.Batch(ruc, batch.Identifier)}.zip", cdrZip, cancellationToken);

        var notes = cdr.Notes.Count == 0 ? null : Json.Serialize(cdr.Notes);
        switch (SunatFaultClassifier.Classify(cdr.ResponseCode))
        {
            case SunatOutcome.Accepted:
                batch.MarkAccepted(cdr.ResponseCode, cdr.Description, notes);
                break;
            case SunatOutcome.Rejected:
            case SunatOutcome.Content:
                batch.MarkRejected(cdr.ResponseCode, cdr.Description, notes);
                break;
            default:
                batch.MarkNeedsReview(ErrorCategory.Internal, cdr.ResponseCode, cdr.Description);
                break;
        }

        return true;
    }

    private async Task FinishBatchAsync(VoidBatch batch, CancellationToken cancellationToken)
    {
        batch.UpdatedAt = time.UtcNow();
        if (batch.Status is VoidBatchStatus.Accepted or VoidBatchStatus.Rejected or VoidBatchStatus.Error)
        {
            var ids = batch.Items.Select(i => i.DocumentId).ToList();
            var documents = await db.Documents.Where(d => ids.Contains(d.Id)).ToListAsync(cancellationToken);
            foreach (var document in documents)
            {
                document.UpdatedAt = batch.UpdatedAt;
                if (batch.Status == VoidBatchStatus.Accepted)
                {
                    document.MarkVoided();
                    await webhooks.PublishAsync(WebhookEvents.DocumentVoided, EventData(document), cancellationToken);
                }
                else
                {
                    document.RevertVoiding();
                }
            }

            if (batch.Status != VoidBatchStatus.Accepted)
            {
                await webhooks.PublishAsync(
                    WebhookEvents.VoidRejected,
                    new { voidBatchId = batch.Id, externalId = batch.ExternalId, status = batch.Status.ToString(), sunatCode = batch.SunatCode },
                    cancellationToken);
            }
        }

        await SaveOutcomeAsync(batch.Id, cancellationToken);
        LogOutcome(logger, tenantContext.TenantId, batch.Id, batch.Status.ToString(), batch.SunatCode);
    }
}
