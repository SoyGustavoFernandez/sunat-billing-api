namespace SunatBilling.Domain.Taxes;

public sealed record DocumentTotals
{
    public decimal TaxableAmount { get; init; }
    public decimal ExemptAmount { get; init; }
    public decimal UnaffectedAmount { get; init; }
    public decimal IgvAmount { get; init; }
    public decimal FreeAmount { get; init; }
    public decimal FreeIgvAmount { get; init; }
    public decimal LineExtensionAmount { get; init; }
    public decimal TaxInclusiveAmount { get; init; }
    public decimal TotalAmount { get; init; }
}
