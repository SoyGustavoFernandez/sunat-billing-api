using System.Security.Cryptography;

namespace SunatBilling.Infrastructure.Persistence;

public sealed class DocumentStore(AppDbContext db, ITenantContext tenantContext, TimeProvider time) : IDocumentStore
{
    public async Task SaveAsync(FileOwner owner, FileKind kind, string fileName, byte[] content, CancellationToken cancellationToken)
    {
        var file = await Query(owner, kind).FirstOrDefaultAsync(cancellationToken);
        if (file is null)
        {
            db.DocumentFiles.Add(new DocumentFile
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantContext.TenantId,
                DocumentId = owner.DocumentId,
                VoidBatchId = owner.VoidBatchId,
                Kind = kind,
                FileName = fileName,
                Content = content,
                Sha256 = SHA256.HashData(content),
                CreatedAt = time.GetUtcNow().UtcDateTime
            });
            return;
        }

        file.FileName = fileName;
        file.Content = content;
        file.Sha256 = SHA256.HashData(content);
    }

    public Task<DocumentFile?> GetAsync(FileOwner owner, FileKind kind, CancellationToken cancellationToken) =>
        Query(owner, kind).AsNoTracking().FirstOrDefaultAsync(cancellationToken);

    private IQueryable<DocumentFile> Query(FileOwner owner, FileKind kind) =>
        db.DocumentFiles.Where(f => f.DocumentId == owner.DocumentId && f.VoidBatchId == owner.VoidBatchId && f.Kind == kind);
}
