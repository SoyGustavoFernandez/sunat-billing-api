namespace SunatBilling.Application.Features.Documents;

public sealed record LineRequest
{
    public string? Code { get; init; }

    // SUNAT product catalog code (UNSPSC), optional today and mandatory from 2027
    public string? SunatProductCode { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? UnitCode { get; init; }
    public decimal Quantity { get; init; }

    // For gratuitous lines this is the unit reference value without IGV
    public decimal UnitPrice { get; init; }
    public decimal? Discount { get; init; }

    // taxed (default), exempt, unaffected or free
    public string? TaxType { get; init; }

    // Catalog 07 code, only for free lines (default 15)
    public string? AffectationCode { get; init; }
}
