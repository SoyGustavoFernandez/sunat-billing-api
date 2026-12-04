using Dapper;
using Microsoft.Data.SqlClient;
using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Documents;
using SunatBilling.Application.Features.Voids;
using SunatBilling.Domain.Sunat;

namespace SunatBilling.Infrastructure.Persistence;

public sealed class DocumentReadRepository(SqlOptions sql) : IDocumentReadRepository
{
    private const string DocumentSql = """
        SELECT d.Id, d.ExternalId, d.DocumentType, d.Series, d.Number, d.IssueDate, d.Currency, d.Status,
               d.TaxableAmount, d.ExemptAmount, d.UnaffectedAmount, d.FreeAmount, d.IgvAmount, d.TotalAmount,
               d.DigestValue, d.PayloadJson, d.SunatCode, d.SunatDescription, d.SunatNotesJson, d.ErrorCategory,
               d.CreatedAt, d.UpdatedAt, t.Ruc,
               CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.DocumentFiles f
                                      WHERE f.TenantId = d.TenantId AND f.DocumentId = d.Id AND f.Kind = 'Cdr') THEN 1 ELSE 0 END AS bit) AS HasCdr,
               a.Id AS AffectedId, a.DocumentType AS AffectedType, a.Series AS AffectedSeries, a.Number AS AffectedNumber
        FROM dbo.Documents d
        INNER JOIN dbo.Tenants t ON t.Id = d.TenantId
        LEFT JOIN dbo.Documents a ON a.TenantId = d.TenantId AND a.Id = d.AffectedDocumentId
        WHERE d.TenantId = @TenantId AND d.Id = @Id;
        """;

    private const string BatchSql = """
        SELECT Id, ExternalId, Kind, Identifier, ReferenceDate, Status, Ticket, SunatCode, SunatDescription, SunatNotesJson,
               ErrorCategory, CreatedAt, UpdatedAt
        FROM dbo.VoidBatches
        WHERE TenantId = @TenantId AND Id = @Id;
        SELECT DocumentId FROM dbo.VoidBatchItems WHERE TenantId = @TenantId AND VoidBatchId = @Id ORDER BY LineNumber;
        """;

    private const int DeadlockVictim = 1205;
    private const int ReadAttempts = 4;

    public Task<DocumentDto?> GetDocumentAsync(Guid tenantId, Guid documentId, CancellationToken cancellationToken) =>
        RetryDeadlockAsync(() => ReadDocumentAsync(tenantId, documentId, cancellationToken));

    public Task<VoidBatchDto?> GetVoidBatchAsync(Guid tenantId, Guid batchId, CancellationToken cancellationToken) =>
        RetryDeadlockAsync(() => ReadVoidBatchAsync(tenantId, batchId, cancellationToken));

    // Without row versioning a read can lose a deadlock against the writer of the same document, reading again is safe
    private static async Task<T> RetryDeadlockAsync<T>(Func<Task<T>> read)
    {
        for (var attempt = 1; attempt < ReadAttempts; attempt++)
        {
            try
            {
                return await read();
            }
            catch (SqlException ex) when (ex.Number == DeadlockVictim)
            {
                await Task.Delay(20 * attempt);
            }
        }

        // The last attempt lets the error through
        return await read();
    }

    private async Task<DocumentDto?> ReadDocumentAsync(Guid tenantId, Guid documentId, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(sql.ConnectionString);
        var row = await connection.QuerySingleOrDefaultAsync<DocumentRow>(
            new CommandDefinition(DocumentSql, new { TenantId = tenantId, Id = documentId }, cancellationToken: cancellationToken));
        return row is null ? null : Map(row);
    }

    private async Task<VoidBatchDto?> ReadVoidBatchAsync(Guid tenantId, Guid batchId, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(sql.ConnectionString);
        await using var reader = await connection.QueryMultipleAsync(
            new CommandDefinition(BatchSql, new { TenantId = tenantId, Id = batchId }, cancellationToken: cancellationToken));
        var row = await reader.ReadSingleOrDefaultAsync<VoidBatchRow>();
        if (row is null)
        {
            return null;
        }

        return new VoidBatchDto
        {
            Id = row.Id,
            ExternalId = row.ExternalId,
            Kind = row.Kind,
            Identifier = row.Identifier,
            ReferenceDate = DateOnly.FromDateTime(row.ReferenceDate),
            Status = row.Status,
            Ticket = row.Ticket,
            Sunat = SunatErrorCatalog.Response(row.SunatCode, row.SunatDescription, row.SunatNotesJson),
            Error = SunatErrorCatalog.For(row.Status, row.ErrorCategory),
            DocumentIds = (await reader.ReadAsync<Guid>()).ToList(),
            Links = new VoidLinksDto($"/api/v1/documents/voided/{row.Id}"),
            CreatedAt = Utc(row.CreatedAt),
            UpdatedAt = Utc(row.UpdatedAt)
        };
    }

    private static DocumentDto Map(DocumentRow row)
    {
        var self = $"/api/v1/documents/{row.Id}";
        var content = Json.Deserialize<DocumentContent>(row.PayloadJson);
        return new DocumentDto
        {
            Id = row.Id,
            ExternalId = row.ExternalId,
            DocumentType = row.DocumentType,
            Series = row.Series,
            Number = row.Number,
            FullNumber = DocumentNumbers.Format(row.Series, row.Number),
            IssueDate = DateOnly.FromDateTime(row.IssueDate),
            Currency = row.Currency,
            Status = row.Status,
            Totals = new TotalsDto(row.TaxableAmount, row.ExemptAmount, row.UnaffectedAmount, row.FreeAmount, row.IgvAmount, row.TotalAmount),
            DigestValue = row.DigestValue,
            QrContent = QrContent.Build(row.Ruc, content, row.DigestValue),
            Sunat = SunatErrorCatalog.Response(row.SunatCode, row.SunatDescription, row.SunatNotesJson),
            Error = SunatErrorCatalog.For(row.Status, row.ErrorCategory),
            AffectedDocument = row.AffectedId is null
                ? null
                : new AffectedDocumentDto(row.AffectedId.Value, row.AffectedType!, row.AffectedSeries!, row.AffectedNumber!.Value),
            Links = new DocumentLinksDto(self, $"{self}/xml", row.HasCdr ? $"{self}/cdr" : null, $"{self}/pdf"),
            CreatedAt = Utc(row.CreatedAt),
            UpdatedAt = Utc(row.UpdatedAt)
        };
    }

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
