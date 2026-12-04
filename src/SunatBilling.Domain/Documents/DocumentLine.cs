using SunatBilling.Domain.Taxes;

namespace SunatBilling.Domain.Documents;

public sealed record DocumentLine
{
    public required string Description { get; init; }
    public required string UnitCode { get; init; }
    public required LineAmounts Amounts { get; init; }
    public string? Code { get; init; }
    public string? SunatProductCode { get; init; }
}
