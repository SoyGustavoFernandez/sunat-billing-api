using Dapper;
using Microsoft.EntityFrameworkCore.Storage;

namespace SunatBilling.Infrastructure.Persistence;

public sealed class SqlTransactionLock(AppDbContext db) : ITransactionLock
{
    private const string LockSql = """
        DECLARE @Granted int;
        EXEC @Granted = sp_getapplock @Resource = @Name, @LockMode = 'Exclusive', @LockOwner = 'Transaction';
        IF @Granted < 0
            THROW 50002, 'The application lock was not granted.', 1;
        """;

    public Task AcquireAsync(Guid tenantId, string resource, CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("Locking requires an open transaction.");

        // The database compares text ignoring case and trailing spaces, lock names must do the same
        var name = $"{tenantId:N}|{resource.TrimEnd().ToUpperInvariant()}";
        return db.Database.GetDbConnection()
            .ExecuteAsync(new CommandDefinition(LockSql, new { Name = name }, transaction, cancellationToken: cancellationToken));
    }
}
