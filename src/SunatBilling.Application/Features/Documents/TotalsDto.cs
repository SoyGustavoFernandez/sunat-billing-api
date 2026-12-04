namespace SunatBilling.Application.Features.Documents;

public sealed record TotalsDto(
    decimal TaxableAmount,
    decimal ExemptAmount,
    decimal UnaffectedAmount,
    decimal FreeAmount,
    decimal IgvAmount,
    decimal TotalAmount);
