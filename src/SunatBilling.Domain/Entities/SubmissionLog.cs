namespace SunatBilling.Domain.Entities;

public sealed class SubmissionLog : ITenantOwned
{
    public long Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? DocumentId { get; set; }
    public Guid? VoidBatchId { get; set; }
    public required string Operation { get; set; }
    public int AttemptNumber { get; set; }
    public DateTime StartedAt { get; set; }
    public int DurationMs { get; set; }
    public int? HttpStatus { get; set; }
    public required string Outcome { get; set; }
    public string? SunatCode { get; set; }
    public string? Message { get; set; }
}
