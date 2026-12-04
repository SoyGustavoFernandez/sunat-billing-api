namespace SunatBilling.Application.Abstractions;

public interface IDocumentStore
{
    // Inserts or replaces within the current unit of work, persisted by SaveChanges
    Task SaveAsync(FileOwner owner, FileKind kind, string fileName, byte[] content, CancellationToken cancellationToken);

    Task<DocumentFile?> GetAsync(FileOwner owner, FileKind kind, CancellationToken cancellationToken);
}
