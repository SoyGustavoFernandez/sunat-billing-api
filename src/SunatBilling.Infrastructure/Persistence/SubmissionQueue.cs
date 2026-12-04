using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Options;

namespace SunatBilling.Infrastructure.Persistence;

// Cross tenant by design, the worker switches to the claimed tenant afterwards
public sealed class SubmissionQueue(SqlOptions sql, IOptions<SubmissionOptions> options) : ISubmissionQueue
{
    private const string ClaimDocument = """
        UPDATE TOP (1) d
        SET Status = 'Sending', LockId = @LockId, LockedUntil = DATEADD(SECOND, @Lease, SYSUTCDATETIME()), AttemptCount = AttemptCount + 1
        OUTPUT inserted.TenantId, inserted.Id
        FROM dbo.Documents d WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE d.Status IN ('Pending', 'Sending')
          AND d.NextAttemptAt <= SYSUTCDATETIME()
          AND (d.LockedUntil IS NULL OR d.LockedUntil < SYSUTCDATETIME());
        """;

    private const string ClaimBatch = """
        UPDATE TOP (1) b
        SET Status = CASE WHEN Status = 'AwaitingTicket' THEN Status ELSE 'Sending' END,
            LockId = @LockId, LockedUntil = DATEADD(SECOND, @Lease, SYSUTCDATETIME()), AttemptCount = AttemptCount + 1
        OUTPUT inserted.TenantId, inserted.Id
        FROM dbo.VoidBatches b WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE b.Status IN ('Pending', 'Sending', 'AwaitingTicket')
          AND b.NextAttemptAt <= SYSUTCDATETIME()
          AND (b.LockedUntil IS NULL OR b.LockedUntil < SYSUTCDATETIME());
        """;

    public async Task<WorkItem?> ClaimNextAsync(CancellationToken cancellationToken) =>
        await ClaimAsync(ClaimDocument, WorkItemKind.Document, cancellationToken)
        ?? await ClaimAsync(ClaimBatch, WorkItemKind.VoidBatch, cancellationToken);

    private async Task<WorkItem?> ClaimAsync(string statement, WorkItemKind kind, CancellationToken cancellationToken)
    {
        var lockId = Guid.NewGuid();
        await using var connection = new SqlConnection(sql.ConnectionString);
        var row = await connection.QuerySingleOrDefaultAsync<(Guid TenantId, Guid Id)?>(new CommandDefinition(
            statement, new { LockId = lockId, Lease = options.Value.LeaseSeconds }, cancellationToken: cancellationToken));
        return row is null ? null : new WorkItem(kind, row.Value.TenantId, row.Value.Id, lockId);
    }
}
