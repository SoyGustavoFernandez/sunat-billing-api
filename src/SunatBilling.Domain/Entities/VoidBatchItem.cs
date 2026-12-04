namespace SunatBilling.Domain.Entities;

public sealed class VoidBatchItem : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid VoidBatchId { get; set; }
    public Guid DocumentId { get; set; }
    public int LineNumber { get; set; }
    public required string Reason { get; set; }
    public bool IsActive { get; set; } = true;
}
