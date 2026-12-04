namespace SunatBilling.Infrastructure.Persistence;

internal sealed class VoidBatchRow
{
    public Guid Id { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Identifier { get; set; } = string.Empty;
    public DateTime ReferenceDate { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Ticket { get; set; }
    public string? SunatCode { get; set; }
    public string? SunatDescription { get; set; }
    public string? SunatNotesJson { get; set; }
    public string? ErrorCategory { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
