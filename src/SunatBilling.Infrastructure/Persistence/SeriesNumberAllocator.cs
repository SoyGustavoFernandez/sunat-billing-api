using Dapper;
using Microsoft.EntityFrameworkCore.Storage;

namespace SunatBilling.Infrastructure.Persistence;

public sealed class SeriesNumberAllocator(AppDbContext db) : ISeriesNumberAllocator
{
    // Row locks only: range locks on missing keys deadlock sales of different new series
    private const string AllocateSql = """
        SET NOCOUNT ON;
        DECLARE @Result TABLE (LastNumber int);
        -- Column typed keys: nvarchar parameters would scan the table and lock the rows of other series
        DECLARE @TypeKey char(2) = @DocumentType;
        DECLARE @SeriesKey varchar(8) = @Series;
        UPDATE dbo.Series WITH (ROWLOCK)
        SET LastNumber = CASE WHEN @Requested IS NULL THEN LastNumber + 1
                              WHEN @Requested > LastNumber THEN @Requested
                              ELSE LastNumber END,
            UpdatedAt = SYSUTCDATETIME()
        OUTPUT inserted.LastNumber INTO @Result
        WHERE TenantId = @TenantId AND DocumentType = @TypeKey AND Series = @SeriesKey;
        IF NOT EXISTS (SELECT 1 FROM @Result)
        BEGIN
            -- First use of the series: only creators of this same series wait for each other
            DECLARE @Resource nvarchar(255) = CONCAT(N'series|', @TenantId, N'|', @DocumentType, N'|', @Series);
            DECLARE @Granted int;
            EXEC @Granted = sp_getapplock @Resource = @Resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction';
            IF @Granted < 0
                THROW 50001, 'The series lock was not granted.', 1;
            UPDATE dbo.Series WITH (ROWLOCK)
            SET LastNumber = CASE WHEN @Requested IS NULL THEN LastNumber + 1
                                  WHEN @Requested > LastNumber THEN @Requested
                                  ELSE LastNumber END,
                UpdatedAt = SYSUTCDATETIME()
            OUTPUT inserted.LastNumber INTO @Result
            WHERE TenantId = @TenantId AND DocumentType = @TypeKey AND Series = @SeriesKey;
            IF NOT EXISTS (SELECT 1 FROM @Result)
                INSERT INTO dbo.Series (TenantId, DocumentType, Series, LastNumber, UpdatedAt)
                OUTPUT inserted.LastNumber INTO @Result
                VALUES (@TenantId, @DocumentType, @Series, COALESCE(@Requested, 1), SYSUTCDATETIME());
        END;
        SELECT LastNumber FROM @Result;
        """;

    private const string LockSql = """
        SELECT COUNT(1) FROM dbo.Documents WITH (UPDLOCK, ROWLOCK) WHERE TenantId = @TenantId AND Id = @DocumentId;
        """;

    public async Task<int> AllocateAsync(Guid tenantId, string documentType, string series, int? requested, CancellationToken cancellationToken)
    {
        var last = await ExecuteAsync(
            AllocateSql, new { TenantId = tenantId, DocumentType = documentType, Series = series, Requested = requested }, cancellationToken);
        return requested ?? last;
    }

    public Task LockDocumentAsync(Guid tenantId, Guid documentId, CancellationToken cancellationToken) =>
        ExecuteAsync(LockSql, new { TenantId = tenantId, DocumentId = documentId }, cancellationToken);

    private Task<int> ExecuteAsync(string sql, object parameters, CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("Numbering and locking require an open transaction.");
        return db.Database.GetDbConnection()
            .ExecuteScalarAsync<int>(new CommandDefinition(sql, parameters, transaction, cancellationToken: cancellationToken));
    }
}
