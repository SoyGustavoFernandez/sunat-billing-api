using SunatBilling.Domain.Enums;

namespace SunatBilling.Domain.Taxes;

// UnitPrice is the reference value (without IGV) for gratuitous lines
public sealed record LineInput(decimal Quantity, decimal UnitPrice, decimal Discount, TaxType TaxType, string? AffectationCode = null);
