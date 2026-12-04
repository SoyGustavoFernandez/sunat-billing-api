using SunatBilling.Domain.Enums;

namespace SunatBilling.Domain.Entities;

public sealed class DocumentFile : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? DocumentId { get; set; }
    public Guid? VoidBatchId { get; set; }
    public FileKind Kind { get; set; }
    public required string FileName { get; set; }
    public required byte[] Content { get; set; }
    public required byte[] Sha256 { get; set; }
    public DateTime CreatedAt { get; set; }
}
