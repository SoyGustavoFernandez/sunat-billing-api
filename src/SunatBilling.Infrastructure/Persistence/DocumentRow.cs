namespace SunatBilling.Infrastructure.Persistence;

internal sealed class DocumentRow
{
    public Guid Id { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string DocumentType { get; set; } = string.Empty;
    public string Series { get; set; } = string.Empty;
    public int Number { get; set; }
    public DateTime IssueDate { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal TaxableAmount { get; set; }
    public decimal ExemptAmount { get; set; }
    public decimal UnaffectedAmount { get; set; }
    public decimal FreeAmount { get; set; }
    public decimal IgvAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string DigestValue { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = string.Empty;
    public string? SunatCode { get; set; }
    public string? SunatDescription { get; set; }
    public string? SunatNotesJson { get; set; }
    public string? ErrorCategory { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string Ruc { get; set; } = string.Empty;
    public bool HasCdr { get; set; }
    public Guid? AffectedId { get; set; }
    public string? AffectedType { get; set; }
    public string? AffectedSeries { get; set; }
    public int? AffectedNumber { get; set; }
}
