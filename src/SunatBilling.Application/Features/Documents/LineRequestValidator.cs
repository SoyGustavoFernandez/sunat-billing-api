using FluentValidation;
using SunatBilling.Domain.Taxes;

using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Documents;

public sealed class LineRequestValidator : AbstractValidator<LineRequest>
{
    private const decimal MaxValue = 999_999_999m;
    internal const decimal MaxTotal = 999_999_999_999m;

    public LineRequestValidator()
    {
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Document.Line.Description.Invalid");
        RuleFor(x => x.Code).MaximumLength(30).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Document.Line.Code.Invalid");
        RuleFor(x => x.SunatProductCode).Matches(@"^[0-9]{8}\z").WithErrorCode("Document.Line.SunatProductCode.Invalid");
        RuleFor(x => x.UnitCode).Matches(@"^[A-Z0-9]{2,3}\z").WithErrorCode("Document.Line.UnitCode.Invalid");
        RuleFor(x => x.Quantity).Must(v => v > 0 && v <= MaxValue && HasMaxDecimals(v)).WithErrorCode("Document.Line.Quantity.NotPositive");
        RuleFor(x => x.UnitPrice).Must(v => v > 0 && v <= MaxValue && HasMaxDecimals(v)).WithErrorCode("Document.Line.UnitPrice.NotPositive");
        RuleFor(x => x.TaxType).Must(t => t is null or "taxed" or "exempt" or "unaffected" or "free").WithErrorCode("Document.Line.TaxType.Invalid");
        RuleFor(x => x.AffectationCode)
            .Must((line, code) => code is null || (line.TaxType == "free" && AffectationCodes.IsValidFree(code)))
            .WithErrorCode("Document.Line.AffectationCode.Invalid");
        RuleFor(x => x.Discount)
            .Must((line, discount) => discount is null || (discount >= 0 && discount <= MaxValue && IsBelowGross(line, discount.Value)))
            .WithErrorCode("Document.Line.Discount.Invalid");
        RuleFor(x => x.Discount)
            .Must((line, discount) => discount is null or 0m || line.TaxType != "free")
            .WithErrorCode("Document.Line.Discount.Invalid");

        RuleFor(x => x).Must(IsWorthACent).OverridePropertyName("Amount").WithErrorCode("Document.Line.Amount.NotPositive");
    }

    // Keeps the totals, IGV included, inside the numeric limits of SUNAT and the database
    public static bool FitsTotals(IReadOnlyList<LineRequest>? lines) =>
        lines is null || lines.Where(l => l is { Quantity: > 0 and <= MaxValue, UnitPrice: > 0 and <= MaxValue })
            .Sum(l => l.Quantity * l.UnitPrice) <= MaxTotal;

    // A line that rounds to zero can not be informed to SUNAT
    private static bool IsWorthACent(LineRequest line) =>
        line.Quantity is <= 0 or > MaxValue || line.UnitPrice is <= 0 or > MaxValue || line.Discount is < 0 or > MaxValue
        || Math.Round((line.Quantity * line.UnitPrice) - (line.Discount ?? 0m), 2, MidpointRounding.AwayFromZero) > 0m;

    private static bool HasMaxDecimals(decimal value) => decimal.Round(value, 10) == value;

    private static bool IsBelowGross(LineRequest line, decimal discount) =>
        line.Quantity is > 0 and <= MaxValue && line.UnitPrice is > 0 and <= MaxValue
        && discount < Math.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero);
}
