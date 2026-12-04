using SunatBilling.Domain.Taxes;

namespace SunatBilling.Domain.Documents;

// Normalized commercial content, persisted as JSON and used to build XML, PDF and summaries
public sealed record DocumentContent
{
    public required string DocumentType { get; init; }
    public required string Series { get; init; }
    public required int Number { get; init; }
    public required DateOnly IssueDate { get; init; }
    public required TimeOnly IssueTime { get; init; }
    public required string Currency { get; init; }
    public required string EstablishmentCode { get; init; }
    public required bool PricesIncludeIgv { get; init; }
    public required decimal IgvRate { get; init; }
    public required Customer Customer { get; init; }
    public required IReadOnlyList<DocumentLine> Lines { get; init; }
    public required DocumentTotals Totals { get; init; }
    public IReadOnlyList<Installment> Installments { get; init; } = [];
    public NoteInfo? Note { get; init; }
    public Branch? Branch { get; init; }
}
