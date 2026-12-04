using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Options;
using SunatBilling.Domain.Sunat;

namespace SunatBilling.Application.Services;

// Sends an already claimed item, always with the persisted bytes, and applies the answer
public partial class SubmissionProcessor(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    ISunatSoapClient sunat,
    ICdrParser cdrParser,
    IDocumentStore store,
    TenantSecrets secrets,
    WebhookPublisher webhooks,
    IOptions<SubmissionOptions> options,
    TimeProvider time,
    ILogger<SubmissionProcessor> logger)
{
    private static readonly TimeSpan TicketLimit = TimeSpan.FromHours(72);

    public Task ProcessAsync(WorkItem item, CancellationToken cancellationToken)
    {
        db.Reset();
        return item.Kind == WorkItemKind.Document
            ? ProcessDocumentAsync(item, cancellationToken)
            : ProcessBatchAsync(item, cancellationToken);
    }

    private async Task ProcessDocumentAsync(WorkItem item, CancellationToken cancellationToken)
    {
        var document = await db.Documents.SingleOrDefaultAsync(d => d.Id == item.Id, cancellationToken);
        if (document is null || document.LockId != item.LockId)
        {
            return;
        }

        var content = Json.Deserialize<DocumentContent>(document.PayloadJson);
        var lastDay = options.Value.Deadlines.LastSubmissionDay(document.DocumentType, content.Note?.AffectedDocumentType, document.IssueDate);
        if (time.LimaToday() > lastDay)
        {
            Expire(document);
            await FinishDocumentAsync(document, cancellationToken);
            return;
        }

        var credentials = await secrets.GetSolCredentialsAsync(cancellationToken);
        var zip = await store.GetAsync(FileOwner.Document(document.Id), FileKind.Zip, cancellationToken)
            ?? throw new InvalidOperationException("The signed package of the document is missing.");

        // Persisted before sending so a crash in the middle is remembered as an unknown outcome
        var unknownBefore = document.HasUnknownOutcome;
        document.HasUnknownOutcome = true;
        await db.SaveChangesAsync(cancellationToken);

        var (reply, log) = await CallAsync("sendBill", document.AttemptCount, () => sunat.SendBillAsync(credentials, zip.FileName, zip.Content, cancellationToken));
        log.DocumentId = document.Id;
        db.SubmissionLogs.Add(log);

        if (reply.Kind != SunatReplyKind.Unreachable || !reply.MayHaveReachedSunat)
        {
            document.HasUnknownOutcome = unknownBefore;
        }

        await ApplyDocumentReplyAsync(document, reply, credentials, cancellationToken);
        log.SunatCode = document.SunatCode;
        await FinishDocumentAsync(document, cancellationToken);
    }

    private async Task ApplyDocumentReplyAsync(Document document, SunatReply reply, SolCredentials credentials, CancellationToken cancellationToken)
    {
        var next = time.UtcNow().Add(RetrySchedule.ForSubmission(document.AttemptCount));
        switch (reply.Kind)
        {
            case SunatReplyKind.Cdr:
                await ApplyDocumentCdrAsync(document, reply.CdrZip!, next, cancellationToken);
                break;
            case SunatReplyKind.Fault:
                switch (SunatFaultClassifier.Classify(reply.Code))
                {
                    case SunatOutcome.Rejected:
                        document.MarkRejected(reply.Code!, reply.Message, null);
                        break;
                    case SunatOutcome.Retry:
                        document.MarkRetry(reply.Code, reply.Message, next);
                        break;
                    case SunatOutcome.Credentials:
                        document.MarkError(ErrorCategory.Credentials, reply.Code, reply.Message);
                        break;
                    case SunatOutcome.Content:
                        document.MarkError(ErrorCategory.Content, reply.Code, reply.Message);
                        break;
                    case SunatOutcome.AlreadyRegistered:
                        await ResolveAlreadyRegisteredAsync(document, reply, credentials, next, cancellationToken);
                        break;
                    default:
                        // An answer we do not understand never counts as proof that SUNAT lacks the document
                        document.MarkNeedsReview(ErrorCategory.Internal, reply.Code, reply.Message);
                        break;
                }

                break;
            default:
                document.MarkRetry(null, reply.Message, next);
                break;
        }
    }

    private async Task ApplyDocumentCdrAsync(Document document, byte[] cdrZip, DateTime next, CancellationToken cancellationToken)
    {
        CdrResult cdr;
        try
        {
            cdr = cdrParser.Parse(cdrZip);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException)
        {
            LogUnreadableCdr(logger, ex.GetType().Name, document.Id);
            document.HasUnknownOutcome = true;
            document.MarkRetry(null, "The CDR could not be read.", next);
            return;
        }

        var notes = cdr.Notes.Count == 0 ? null : Json.Serialize(cdr.Notes);
        switch (SunatFaultClassifier.Classify(cdr.ResponseCode))
        {
            case SunatOutcome.Accepted:
                await store.SaveAsync(FileOwner.Document(document.Id), FileKind.Cdr, await CdrNameAsync(document, cancellationToken), cdrZip, cancellationToken);
                document.MarkAccepted(cdr.ResponseCode, cdr.Description, notes, time.UtcNow());
                break;
            case SunatOutcome.Rejected:
                await store.SaveAsync(FileOwner.Document(document.Id), FileKind.Cdr, await CdrNameAsync(document, cancellationToken), cdrZip, cancellationToken);
                document.MarkRejected(cdr.ResponseCode, cdr.Description, notes);
                break;
            default:
                document.MarkNeedsReview(ErrorCategory.Internal, cdr.ResponseCode, cdr.Description);
                break;
        }
    }

    private async Task ResolveAlreadyRegisteredAsync(
        Document document, SunatReply reply, SolCredentials credentials, DateTime next, CancellationToken cancellationToken)
    {
        if (sunat.CanQueryCdr)
        {
            var ruc = credentials.Username[..11];
            var query = await sunat.GetStatusCdrAsync(credentials, ruc, document.DocumentType, document.Series, document.Number, cancellationToken);
            if (query is { Kind: SunatReplyKind.Cdr, CdrZip: not null })
            {
                var cdr = cdrParser.Parse(query.CdrZip);
                if (cdr.ReferenceId is null || cdr.ReferenceId.EndsWith(DocumentNumbers.Format(document.Series, document.Number), StringComparison.Ordinal))
                {
                    await ApplyDocumentCdrAsync(document, query.CdrZip, next, cancellationToken);
                    return;
                }
            }
        }

        // Never accepted without a CDR and never renumbered automatically
        document.MarkNeedsReview(ErrorCategory.Internal, reply.Code, reply.Message);
    }

    private static void Expire(Document document)
    {
        const string Reason = "The SUNAT submission deadline has passed.";
        if (document.HasUnknownOutcome)
        {
            document.MarkNeedsReview(ErrorCategory.Expired, document.SunatCode, Reason);
        }
        else
        {
            document.MarkError(ErrorCategory.Expired, document.SunatCode, Reason);
        }
    }

    private async Task FinishDocumentAsync(Document document, CancellationToken cancellationToken)
    {
        document.UpdatedAt = time.UtcNow();
        var eventType = document.Status switch
        {
            DocumentStatus.Accepted => WebhookEvents.DocumentAccepted,
            DocumentStatus.Rejected => WebhookEvents.DocumentRejected,
            DocumentStatus.Error => WebhookEvents.DocumentError,
            DocumentStatus.NeedsReview => WebhookEvents.DocumentNeedsReview,
            _ => null
        };
        if (eventType is not null)
        {
            await webhooks.PublishAsync(eventType, EventData(document), cancellationToken);
        }

        await SaveOutcomeAsync(document.Id, cancellationToken);
        LogOutcome(logger, tenantContext.TenantId, document.Id, document.Status.ToString(), document.SunatCode);
    }

    private async Task SaveOutcomeAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another instance took over after our lease expired, its result wins
            LogLeaseLost(logger, id);
            db.Reset();
        }
    }

    private async Task<string> CdrNameAsync(Document document, CancellationToken cancellationToken)
    {
        var ruc = await db.Tenants.Where(t => t.Id == document.TenantId).Select(t => t.Ruc).SingleAsync(cancellationToken);
        return $"R-{SunatFileNames.Document(ruc, document.DocumentType, document.Series, document.Number)}.zip";
    }

    private static object EventData(Document document) => new
    {
        documentId = document.Id,
        externalId = document.ExternalId,
        documentType = document.DocumentType,
        series = document.Series,
        number = document.Number,
        status = document.Status.ToString(),
        sunatCode = document.SunatCode
    };

    private async Task<(SunatReply Reply, SubmissionLog Log)> CallAsync(string operation, int attempt, Func<Task<SunatReply>> call)
    {
        var startedAt = time.UtcNow();
        var watch = Stopwatch.StartNew();
        var reply = await call();
        var message = reply.Message is { Length: > 1000 } long_ ? long_[..1000] : reply.Message;
        return (reply, new SubmissionLog
        {
            TenantId = tenantContext.TenantId,
            Operation = operation,
            AttemptNumber = attempt,
            StartedAt = startedAt,
            DurationMs = (int)watch.ElapsedMilliseconds,
            HttpStatus = reply.HttpStatus,
            Outcome = reply.Kind.ToString(),
            Message = message
        });
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Submission of {ItemId} for tenant {TenantId} is {Status} with SUNAT code {SunatCode}")]
    private static partial void LogOutcome(ILogger logger, Guid tenantId, Guid itemId, string status, string? sunatCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unreadable CDR for {ItemId}: {Failure}")]
    private static partial void LogUnreadableCdr(ILogger logger, string failure, Guid itemId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lease lost while saving the result of {ItemId}")]
    private static partial void LogLeaseLost(ILogger logger, Guid itemId);
}
