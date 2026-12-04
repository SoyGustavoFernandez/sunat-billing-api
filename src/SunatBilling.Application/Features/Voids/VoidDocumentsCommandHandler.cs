using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Documents;
using SunatBilling.Application.Options;
using SunatBilling.Application.Services;
using SunatBilling.Domain.Sunat;

namespace SunatBilling.Application.Features.Voids;

public sealed partial class VoidDocumentsCommandHandler(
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
    ILogger<VoidDocumentsCommandHandler> logger) : IRequestHandler<VoidDocumentsCommand, Result<VoidDocumentsResult>>
{
    private const int MaxLinesPerBatch = 500;

    public async Task<Result<VoidDocumentsResult>> Handle(VoidDocumentsCommand request, CancellationToken cancellationToken)
    {
        var hash = Hashing.OfRequest(request);
        var replay = await FindReplayAsync(request.ExternalId, hash, cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        var certificate = await secrets.LoadCertificateAsync(cancellationToken);
        if (certificate.IsFailure)
        {
            return certificate.Error;
        }

        using var signingCertificate = certificate.Value;
        var tenantId = tenantContext.TenantId;
        var issuer = Issuer.From(await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenantId, cancellationToken));
        var claims = new List<WorkItem>();
        try
        {
            await using var transaction = await db.BeginTransactionAsync(cancellationToken);
            // One request per externalId at a time, the loser sees what the winner committed
            await locks.AcquireAsync(tenantId, "void|" + request.ExternalId, cancellationToken);
            var committed = await FindReplayAsync(request.ExternalId, hash, cancellationToken);
            if (committed is not null)
            {
                return committed;
            }

            var ids = request.Documents!.Select(d => d.DocumentId).Order().ToList();
            foreach (var id in ids)
            {
                await numbers.LockDocumentAsync(tenantId, id, cancellationToken);
            }

            var documents = await db.Documents.Where(d => ids.Contains(d.Id)).ToListAsync(cancellationToken);
            var invalid = await ValidateAsync(ids, documents, cancellationToken);
            if (invalid is not null)
            {
                // A concurrent twin of this very request may already hold the documents
                return await FindReplayAsync(request.ExternalId, hash, cancellationToken) ?? invalid;
            }

            var reasons = request.Documents!.ToDictionary(d => d.DocumentId, d => d.Reason.Trim());
            var groups = documents
                .Select(d => (Document: d, Content: Json.Deserialize<DocumentContent>(d.PayloadJson)))
                .GroupBy(x => (Kind: KindOf(x.Content), x.Content.IssueDate))
                .OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.IssueDate);
            foreach (var group in groups)
            {
                foreach (var chunk in group.OrderBy(x => x.Content.Series).ThenBy(x => x.Content.Number).Chunk(MaxLinesPerBatch))
                {
                    var now = time.UtcNow();
                    var today = time.LimaToday();
                    var day = today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    var kind = group.Key.Kind;
                    var sequence = await numbers.AllocateAsync(tenantId, kind.ToString(), day, null, cancellationToken);
                    var identifier = string.Create(CultureInfo.InvariantCulture, $"{kind}-{day}-{sequence}");
                    var lines = chunk.Select(x => new VoidLine(x.Content, reasons[x.Document.Id])).ToList();
                    var voidContent = new VoidContent(kind, identifier, today, group.Key.IssueDate, lines);
                    var signed = signer.Sign(ubl.GenerateVoid(voidContent, issuer), signingCertificate);

                    var batch = new VoidBatch
                    {
                        Id = Guid.CreateVersion7(),
                        TenantId = tenantId,
                        ExternalId = request.ExternalId,
                        RequestHash = hash,
                        Kind = kind,
                        Identifier = identifier,
                        IssueDate = today,
                        ReferenceDate = group.Key.IssueDate,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    batch.Items = chunk.Select((x, i) => new VoidBatchItem
                    {
                        TenantId = tenantId,
                        VoidBatchId = batch.Id,
                        DocumentId = x.Document.Id,
                        LineNumber = i + 1,
                        Reason = reasons[x.Document.Id]
                    }).ToList();
                    var lockId = Guid.NewGuid();
                    batch.Claim(lockId, now, TimeSpan.FromSeconds(options.Value.LeaseSeconds));
                    db.VoidBatches.Add(batch);

                    var name = SunatFileNames.Batch(issuer.Ruc, identifier);
                    await store.SaveAsync(FileOwner.Batch(batch.Id), FileKind.Xml, name + ".xml", signed.Content, cancellationToken);
                    await store.SaveAsync(
                        FileOwner.Batch(batch.Id), FileKind.Zip, name + ".zip", zipper.Pack(name + ".xml", signed.Content), cancellationToken);
                    foreach (var (document, _) in chunk)
                    {
                        document.StartVoiding();
                        document.UpdatedAt = now;
                    }

                    claims.Add(new WorkItem(WorkItemKind.VoidBatch, tenantId, batch.Id, lockId));
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex) when (errors.UniqueViolation(ex) is not null || ex is DbUpdateConcurrencyException)
        {
            db.Reset();
            return await FindReplayAsync(request.ExternalId, hash, cancellationToken)
                ?? Error.Conflict("Void.Document.AlreadyInBatch", "A document is already part of another void request.");
        }

        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(sunatOptions.Value.TimeoutSeconds + 30)))
        {
            foreach (var claim in claims)
            {
                try
                {
                    await processor.ProcessAsync(claim, timeout.Token);
                }
                catch (Exception ex)
                {
                    // The batch is already committed, the queue takes over when the lease expires
                    LogInlineFailure(logger, errors.Describe(ex), claim.Id);
                    db.Reset();
                }
            }
        }

        return new VoidDocumentsResult(request.ExternalId, await ReadAsync(claims.Select(c => c.Id), cancellationToken), false);
    }

    private static VoidBatchKind KindOf(DocumentContent content) =>
        content.DocumentType == DocumentTypes.Receipt || content.Note?.AffectedDocumentType == DocumentTypes.Receipt
            ? VoidBatchKind.RC
            : VoidBatchKind.RA;

    private async Task<Result<VoidDocumentsResult>?> FindReplayAsync(string externalId, byte[] hash, CancellationToken cancellationToken)
    {
        var batches = await db.VoidBatches.AsNoTracking().Where(b => b.ExternalId == externalId).ToListAsync(cancellationToken);
        var active = batches.Where(b => b.IsActive).ToList();
        if (active.Count == 0)
        {
            return null;
        }

        if (active.Exists(b => !b.RequestHash.AsSpan().SequenceEqual(hash)))
        {
            return Error.Conflict("Void.ExternalId.Conflict", "The externalId was already used with different content.");
        }

        var ids = batches.Where(b => b.RequestHash.AsSpan().SequenceEqual(hash)).OrderBy(b => b.CreatedAt).Select(b => b.Id);
        return new VoidDocumentsResult(externalId, await ReadAsync(ids, cancellationToken), true);
    }

    private async Task<IReadOnlyList<VoidBatchDto>> ReadAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var result = new List<VoidBatchDto>();
        foreach (var id in ids)
        {
            result.Add((await reads.GetVoidBatchAsync(tenantContext.TenantId, id, cancellationToken))!);
        }

        return result;
    }

    private async Task<Error?> ValidateAsync(List<Guid> ids, List<Document> documents, CancellationToken cancellationToken)
    {
        if (documents.Count != ids.Count)
        {
            return DocumentErrors.NotFound;
        }

        if (documents.Exists(d => d.Status == DocumentStatus.Voiding))
        {
            return Error.Conflict("Void.Document.AlreadyInBatch", "A document is already being voided.");
        }

        if (documents.Exists(d => d.Status != DocumentStatus.Accepted))
        {
            return Error.Conflict("Void.Document.NotAccepted", "Only accepted documents can be voided.");
        }

        var today = time.LimaToday();
        var deadlines = options.Value.Deadlines;
        if (documents.Exists(d => today > deadlines.LastVoidDay(d.IssueDate, LimaClock.ToLimaDate(d.AcceptedAt ?? d.CreatedAt))))
        {
            return Error.Unprocessable("Void.Document.DeadlineExceeded", "The void deadline of a document has passed.");
        }

        var hasNotes = await db.Documents.AnyAsync(
            d => d.AffectedDocumentId != null && ids.Contains(d.AffectedDocumentId.Value) && !ids.Contains(d.Id)
                && d.Status != DocumentStatus.Rejected && d.Status != DocumentStatus.Error && d.Status != DocumentStatus.Voided,
            cancellationToken);
        return hasNotes ? Error.Conflict("Void.Document.HasActiveNotes", "A document has notes that are still in force.") : null;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Inline submission of void batch {ItemId} failed: {Failure}")]
    private static partial void LogInlineFailure(ILogger logger, string failure, Guid itemId);
}
