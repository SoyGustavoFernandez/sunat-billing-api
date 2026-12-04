using SunatBilling.Domain.Enums;

namespace SunatBilling.Domain.Taxes;

public sealed record LineAmounts
{
    public required decimal Quantity { get; init; }
    public required decimal UnitPrice { get; init; }
    public required decimal Discount { get; init; }
    public required TaxType TaxType { get; init; }
    public required string AffectationCode { get; init; }

    // Line value without IGV after the discount, referential for gratuitous lines
    public required decimal Base { get; init; }
    public required decimal Igv { get; init; }

    // Amount the customer pays for the line, zero for gratuitous lines
    public required decimal Total { get; init; }

    // Unit value without IGV, up to 10 decimals
    public required decimal UnitValue { get; init; }

    // Unit price with IGV (price type 01) or unit reference value (price type 02)
    public required decimal ReferenceUnitPrice { get; init; }

    // Line value before the discount and the discount itself, both without IGV
    public required decimal BaseBeforeDiscount { get; init; }
    public required decimal BaseDiscount { get; init; }
}
