using SunatBilling.Domain.Taxes;

namespace SunatBilling.Application.Features.Documents;

internal static class LineFactory
{
    public static IReadOnlyList<DocumentLine> Create(IReadOnlyList<LineRequest> lines, bool pricesIncludeIgv, decimal igvRate) =>
        lines.Select(line =>
        {
            var taxType = line.TaxType switch
            {
                "exempt" => TaxType.Exempt,
                "unaffected" => TaxType.Unaffected,
                "free" => TaxType.Free,
                _ => TaxType.Taxed
            };
            var input = new LineInput(line.Quantity, line.UnitPrice, line.Discount ?? 0m, taxType, line.AffectationCode);
            return new DocumentLine
            {
                Code = line.Code?.Trim(),
                SunatProductCode = line.SunatProductCode,
                Description = line.Description.Trim(),
                UnitCode = line.UnitCode ?? "NIU",
                Amounts = TaxCalculator.Calculate(input, pricesIncludeIgv, igvRate)
            };
        }).ToList();
}
