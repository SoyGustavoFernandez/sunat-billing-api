using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Tenants;

// Documents stopped by bad credentials go back to the queue with their original bytes
internal static class CredentialErrorRequeuer
{
    // Needs an open transaction, affected documents stay locked until it ends
    public static async Task RequeueAsync(
        Abstractions.IApplicationDbContext db,
        Abstractions.ISeriesNumberAllocator numbers,
        Guid tenantId,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var stopped = await db.Documents
            .Where(d => d.Status == DocumentStatus.Error && d.ErrorCategory == ErrorCategory.Credentials)
            .ToListAsync(cancellationToken);
        // A note of a voided document, or one being voided, stays stopped
        var affectedIds = stopped.Where(d => d.AffectedDocumentId != null).Select(d => d.AffectedDocumentId!.Value).Distinct().Order().ToList();
        foreach (var affectedId in affectedIds)
        {
            await numbers.LockDocumentAsync(tenantId, affectedId, cancellationToken);
        }

        var accepted = await db.Documents
            .Where(d => affectedIds.Contains(d.Id) && d.Status == DocumentStatus.Accepted)
            .Select(d => d.Id)
            .ToListAsync(cancellationToken);
        var now = time.UtcNow();
        foreach (var document in stopped.Where(d => d.AffectedDocumentId is null || accepted.Contains(d.AffectedDocumentId.Value)))
        {
            document.Requeue(now);
            document.UpdatedAt = now;
        }
    }
}
