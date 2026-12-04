using Microsoft.EntityFrameworkCore.Storage;

namespace SunatBilling.Application.Abstractions;

public interface IApplicationDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<TenantCredential> TenantCredentials { get; }
    DbSet<TenantCertificate> TenantCertificates { get; }
    DbSet<ApiKey> ApiKeys { get; }
    DbSet<Document> Documents { get; }
    DbSet<VoidBatch> VoidBatches { get; }
    DbSet<VoidBatchItem> VoidBatchItems { get; }
    DbSet<DocumentFile> DocumentFiles { get; }
    DbSet<SubmissionLog> SubmissionLogs { get; }
    DbSet<WebhookEndpoint> WebhookEndpoints { get; }
    DbSet<WebhookDelivery> WebhookDeliveries { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    // Forgets tracked entities after a failed or rolled back unit of work
    void Reset();
}
