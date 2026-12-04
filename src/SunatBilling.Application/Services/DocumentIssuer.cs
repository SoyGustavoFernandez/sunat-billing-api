using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Documents;
using SunatBilling.Application.Options;
using SunatBilling.Domain.Sunat;

namespace SunatBilling.Application.Services;

// Single entry point that numbers, signs, stores and sends a document exactly once
public partial class DocumentIssuer(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    ISeriesNumberAllocator numbers,
    IUblGenerator ubl,
    IXmlSigner signer,
    IZipPackager zipper,
    IDocumentStore store,
    IDatabaseErrorInspector errors,
    ITransactionLock locks,
    IDocumentReadRepository reads,
    TenantSecrets secrets,
    SubmissionProcessor processor,
    IOptions<SubmissionOptions> options,
    IOptions<SunatOptions> sunatOptions,
    TimeProvider time,
    ILogger<DocumentIssuer> logger)
{
    private static readonly Error ExternalIdConflict =
        Error.Conflict("Document.ExternalId.Conflict", "The externalId was already used with different content.");

    private const int MaxNumber = 99_999_999;

    // Internal signal: a concurrent request with this externalId created its document first
    private static readonly Error TwinCommitted = Error.Conflict("Document.ExternalId.Conflict", "A twin request got there first.");

    public Guid TenantId => tenantContext.TenantId;

    public async Task<Result<IssueDocumentResult>> IssueAsync(DocumentDraft draft, CancellationToken cancellationToken)
    {
        var existing = await FindAsync(draft.ExternalId, cancellationToken);

        // A refused request is only answered as a pure replay of the very row found, never built from
        if (draft.Refusal is not null)
        {
            return existing is not null && existing.RequestHash.AsSpan().SequenceEqual(draft.RequestHash)
                ? await ReplayAsync(existing, draft, true, cancellationToken)
                : draft.Refusal;
        }

        if (existing is not null)
        {
            // A rejected number is consumed, only a corrected request creates a new document
            var sameRequest = existing.RequestHash.AsSpan().SequenceEqual(draft.RequestHash);
            if (existing.Status != DocumentStatus.Rejected || sameRequest)
            {
                return await ReplayAsync(existing, draft, sameRequest, cancellationToken);
            }
        }

        var invalid = ValidateIssueDate(draft.Content);
        if (invalid is not null)
        {
            return invalid;
        }

        var certificate = await secrets.LoadCertificateAsync(cancellationToken);
        if (certificate.IsFailure)
        {
            return certificate.Error;
        }

        using var signingCertificate = certificate.Value;
        var issuer = await GetIssuerAsync(cancellationToken);
        var now = time.UtcNow();
        var id = Guid.CreateVersion7();
        var lockId = Guid.NewGuid();
        Error? refused;
        try
        {
            refused = await CreateAsync(new NewSubmission(id, lockId, now, issuer, signingCertificate), draft, cancellationToken);
        }
        catch (Exception ex) when (errors.UniqueViolation(ex) is "UX_Documents_ExternalId" or "UX_Documents_Number")
        {
            db.Reset();
            return await ReplayWinnerAsync(
                draft, Error.Conflict("Document.Number.Duplicated", "That series and number are already used."), cancellationToken);
        }

        if (ReferenceEquals(refused, TwinCommitted))
        {
            db.Reset();
            var twin = (await FindAsync(draft.ExternalId, cancellationToken))!;
            return await ReplayAsync(twin, draft, twin.RequestHash.AsSpan().SequenceEqual(draft.RequestHash), cancellationToken);
        }

        if (refused is not null)
        {
            // A concurrent twin of this very request may be what used up the amount or the series
            return await ReplayWinnerAsync(draft, refused, cancellationToken);
        }

        await SendAsync(id, lockId);
        return await ResultAsync(id, replayed: false, cancellationToken);
    }

    // Numbers, signs and stores in one transaction, a refusal rolls everything back
    private async Task<Error?> CreateAsync(NewSubmission submission, DocumentDraft draft, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);

        // The unique index frees a rejected externalId, so the lookup is repeated under a lock
        await locks.AcquireAsync(tenantContext.TenantId, "document|" + draft.ExternalId, cancellationToken);
        var twin = await FindAsync(draft.ExternalId, cancellationToken);
        if (twin is not null && (twin.Status != DocumentStatus.Rejected || twin.RequestHash.AsSpan().SequenceEqual(draft.RequestHash)))
        {
            return TwinCommitted;
        }

        if (draft.AffectedDocumentId is { } affectedId
            && await ValidateAffectedAsync(affectedId, submission.Id, draft.Content, cancellationToken) is { } affectedError)
        {
            return affectedError;
        }

        var number = await numbers.AllocateAsync(
            tenantContext.TenantId, draft.Content.DocumentType, draft.Content.Series, draft.RequestedNumber, cancellationToken);
        if (number > MaxNumber)
        {
            return Error.Unprocessable("Document.Series.Exhausted", "The series reached its last number, use another series.");
        }

        var content = draft.Content with { Number = number };
        var signed = signer.Sign(ubl.Generate(content, submission.Issuer), submission.Certificate);
        var document = NewDocument(submission.Id, draft, content, signed.DigestValue, submission.Now);
        document.Claim(submission.LockId, submission.Now, TimeSpan.FromSeconds(options.Value.LeaseSeconds));
        db.Documents.Add(document);
        await SaveFilesAsync(submission.Id, submission.Issuer.Ruc, content, signed.Content, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    private Task<Document?> FindAsync(string externalId, CancellationToken cancellationToken) =>
        db.Documents
            .Where(d => d.ExternalId == externalId)
            .OrderBy(d => d.Status == DocumentStatus.Rejected ? 1 : 0)
            .ThenByDescending(d => d.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<Result<IssueDocumentResult>> ReplayAsync(
        Document existing, DocumentDraft draft, bool sameRequest, CancellationToken cancellationToken)
    {
        var correctable = existing.Status == DocumentStatus.Error && existing.ErrorCategory is ErrorCategory.Content or ErrorCategory.Credentials;
        if (!sameRequest)
        {
            // Only a document SUNAT provably never received may be rebuilt under its number
            var sameIdentity = existing.DocumentType == draft.Content.DocumentType && existing.Series == draft.Content.Series
                && (draft.RequestedNumber is null || draft.RequestedNumber == existing.Number);
            return correctable && !existing.HasUnknownOutcome && sameIdentity
                ? await RebuildAsync(existing, draft, cancellationToken)
                : ExternalIdConflict;
        }

        if (correctable && await ResendAsync(existing, cancellationToken) is { } refused)
        {
            return refused;
        }

        return await ResultAsync(existing.Id, replayed: true, cancellationToken);
    }

    // Sends the same bytes again, a note only while the document it affects is still accepted
    private async Task<Error?> ResendAsync(Document document, CancellationToken cancellationToken)
    {
        var now = time.UtcNow();
        var lockId = Guid.NewGuid();
        try
        {
            await using var transaction = await db.BeginTransactionAsync(cancellationToken);
            if (document.AffectedDocumentId is { } affectedId)
            {
                await numbers.LockDocumentAsync(tenantContext.TenantId, affectedId, cancellationToken);
                if (!await db.Documents.AnyAsync(d => d.Id == affectedId && d.Status == DocumentStatus.Accepted, cancellationToken))
                {
                    return DocumentErrors.AffectedNotAccepted;
                }
            }

            document.Requeue(now);
            document.Claim(lockId, now, TimeSpan.FromSeconds(options.Value.LeaseSeconds));
            document.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone else already moved it, the caller reads the current state
            db.Reset();
            return null;
        }

        await SendAsync(document.Id, lockId);
        return null;
    }

    private async Task<Result<IssueDocumentResult>> RebuildAsync(Document document, DocumentDraft draft, CancellationToken cancellationToken)
    {
        var invalid = ValidateIssueDate(draft.Content);
        if (invalid is not null)
        {
            return invalid;
        }

        var certificate = await secrets.LoadCertificateAsync(cancellationToken);
        if (certificate.IsFailure)
        {
            return certificate.Error;
        }

        using var signingCertificate = certificate.Value;
        var issuer = await GetIssuerAsync(cancellationToken);
        var content = draft.Content with { Number = document.Number };
        var signed = signer.Sign(ubl.Generate(content, issuer), signingCertificate);
        var now = time.UtcNow();
        var lockId = Guid.NewGuid();

        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        if (draft.AffectedDocumentId is { } affectedId
            && await ValidateAffectedAsync(affectedId, document.Id, content, cancellationToken) is { } affectedError)
        {
            return affectedError;
        }

        document.Requeue(now);
        document.Claim(lockId, now, TimeSpan.FromSeconds(options.Value.LeaseSeconds));
        Fill(document, content);
        document.RequestHash = draft.RequestHash;
        document.DigestValue = signed.DigestValue;
        document.AffectedDocumentId = draft.AffectedDocumentId;
        document.UpdatedAt = now;
        await SaveFilesAsync(document.Id, issuer.Ruc, content, signed.Content, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Concurrency.Conflict", "The document changed while it was being rebuilt.");
        }

        await SendAsync(document.Id, lockId);
        return await ResultAsync(document.Id, replayed: true, cancellationToken);
    }

    private async Task SaveFilesAsync(Guid id, string ruc, DocumentContent content, byte[] xml, CancellationToken cancellationToken)
    {
        var name = SunatFileNames.Document(ruc, content.DocumentType, content.Series, content.Number);
        await store.SaveAsync(FileOwner.Document(id), FileKind.Xml, name + ".xml", xml, cancellationToken);
        await store.SaveAsync(FileOwner.Document(id), FileKind.Zip, name + ".zip", zipper.Pack(name + ".xml", xml), cancellationToken);
    }

    // The attempt survives a client disconnect, the queue retries whatever fails here
    private async Task SendAsync(Guid documentId, Guid lockId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(sunatOptions.Value.TimeoutSeconds + 30));
        try
        {
            await processor.ProcessAsync(new WorkItem(WorkItemKind.Document, tenantContext.TenantId, documentId, lockId), timeout.Token);
        }
        catch (Exception ex)
        {
            // The document is already committed, the queue takes over when the lease expires
            LogInlineFailure(logger, errors.Describe(ex), documentId);
            db.Reset();
        }
    }

    private async Task<Result<IssueDocumentResult>> ResultAsync(Guid id, bool replayed, CancellationToken cancellationToken)
    {
        var dto = await reads.GetDocumentAsync(tenantContext.TenantId, id, cancellationToken)
            ?? throw new InvalidOperationException("The issued document can not be read back.");
        var payload = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(d => d.PayloadJson).SingleAsync(cancellationToken);
        var warnings = BranchWarnings.For(Json.Deserialize<DocumentContent>(payload), await GetIssuerAsync(cancellationToken));
        if (warnings is not null)
        {
            LogBranchWarning(logger, id, tenantContext.TenantId, BranchWarnings.MissingCode);
        }

        return new IssueDocumentResult(dto with { Warnings = warnings }, replayed);
    }

    private async Task<Issuer> GetIssuerAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        return Issuer.From(await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenantId, cancellationToken));
    }

    // A concurrent request with the same externalId that got there first answers for this one
    private async Task<Result<IssueDocumentResult>> ReplayWinnerAsync(DocumentDraft draft, Error otherwise, CancellationToken cancellationToken)
    {
        var winner = await FindAsync(draft.ExternalId, cancellationToken);
        if (winner is null || winner.Status == DocumentStatus.Rejected)
        {
            return otherwise;
        }

        return await ReplayAsync(winner, draft, winner.RequestHash.AsSpan().SequenceEqual(draft.RequestHash), cancellationToken);
    }

    private Error? ValidateIssueDate(DocumentContent content)
    {
        // The future check goes first, adding days to the last representable date would overflow
        var today = time.LimaToday();
        return content.IssueDate > today
            || today > options.Value.Deadlines.LastSubmissionDay(content.DocumentType, content.Note?.AffectedDocumentType, content.IssueDate)
            ? Error.Validation("Document.IssueDate.Invalid", "The issue date is in the future or past the SUNAT submission deadline.")
            : null;
    }

    private async Task<Error?> ValidateAffectedAsync(Guid affectedId, Guid noteId, DocumentContent note, CancellationToken cancellationToken)
    {
        await numbers.LockDocumentAsync(tenantContext.TenantId, affectedId, cancellationToken);
        var affected = await db.Documents.AsNoTracking().SingleAsync(d => d.Id == affectedId, cancellationToken);
        if (affected.Status != DocumentStatus.Accepted)
        {
            return DocumentErrors.AffectedNotAccepted;
        }

        if (note.DocumentType != DocumentTypes.CreditNote)
        {
            return null;
        }

        // A note stopped by content or credentials can still be sent, so its amount stays reserved
        var credited = await db.Documents
            .Where(d => d.AffectedDocumentId == affectedId && d.Id != noteId && d.DocumentType == DocumentTypes.CreditNote
                && d.Status != DocumentStatus.Rejected && d.Status != DocumentStatus.Voided
                && (d.Status != DocumentStatus.Error || d.ErrorCategory != ErrorCategory.Expired))
            .SumAsync(d => d.TotalAmount, cancellationToken);
        return credited + note.Totals.TotalAmount > affected.TotalAmount
            ? Error.Unprocessable("Document.Affected.AmountExceeded", "Credit notes would exceed the affected document total.")
            : null;
    }

    private Document NewDocument(Guid id, DocumentDraft draft, DocumentContent content, string digest, DateTime now)
    {
        var document = new Document
        {
            Id = id,
            TenantId = tenantContext.TenantId,
            ExternalId = draft.ExternalId,
            RequestHash = draft.RequestHash,
            DocumentType = content.DocumentType,
            Series = content.Series,
            Number = content.Number,
            Currency = content.Currency,
            CustomerDocType = content.Customer.DocumentType,
            CustomerDocNumber = content.Customer.DocumentNumber,
            CustomerName = content.Customer.Name,
            AffectedDocumentId = draft.AffectedDocumentId,
            PayloadJson = string.Empty,
            DigestValue = digest,
            CreatedAt = now,
            UpdatedAt = now
        };
        Fill(document, content);
        return document;
    }

    private static void Fill(Document document, DocumentContent content)
    {
        document.IssueDate = content.IssueDate;
        document.IssueTime = content.IssueTime;
        document.Currency = content.Currency;
        document.CustomerDocType = content.Customer.DocumentType;
        document.CustomerDocNumber = content.Customer.DocumentNumber;
        document.CustomerName = content.Customer.Name;
        document.TaxableAmount = content.Totals.TaxableAmount;
        document.ExemptAmount = content.Totals.ExemptAmount;
        document.UnaffectedAmount = content.Totals.UnaffectedAmount;
        document.FreeAmount = content.Totals.FreeAmount;
        document.IgvAmount = content.Totals.IgvAmount;
        document.TotalAmount = content.Totals.TotalAmount;
        document.NoteReasonCode = content.Note?.ReasonCode;
        document.PayloadJson = Json.Serialize(content);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Inline submission of {ItemId} failed: {Failure}")]
    private static partial void LogInlineFailure(ILogger logger, string failure, Guid itemId);

    // Identifiers only, the addresses stay out of the log
    [LoggerMessage(Level = LogLevel.Warning, Message = "Document {DocumentId} of tenant {TenantId} answered with {WarningCode}")]
    private static partial void LogBranchWarning(ILogger logger, Guid documentId, Guid tenantId, string warningCode);
}
