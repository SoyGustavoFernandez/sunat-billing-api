namespace SunatBilling.Infrastructure.Pdf;

// One item already formatted as it is printed
internal sealed record PrintRow(
    string? Code,
    string Description,
    string Quantity,
    string Unit,
    string UnitPrice,
    string Discount,
    bool HasDiscount,
    string Amount);
