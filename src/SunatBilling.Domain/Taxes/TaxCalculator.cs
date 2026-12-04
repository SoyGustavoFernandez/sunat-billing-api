using SunatBilling.Domain.Common;
using SunatBilling.Domain.Enums;

namespace SunatBilling.Domain.Taxes;

public static class TaxCalculator
{
    public static LineAmounts Calculate(LineInput line, bool pricesIncludeIgv, decimal igvRate)
    {
        var code = AffectationCodes.For(line.TaxType, line.AffectationCode);
        if (line.TaxType == TaxType.Free)
        {
            return CalculateFree(line, code, igvRate);
        }

        var gross = Money.Round((line.Quantity * line.UnitPrice) - line.Discount);
        var grossBeforeDiscount = Money.Round(line.Quantity * line.UnitPrice);
        var taxedWithIgv = line.TaxType == TaxType.Taxed && pricesIncludeIgv;
        var divisor = taxedWithIgv ? 1m + igvRate : 1m;

        // With IGV included the charged total is fixed and the base is derived from it
        var baseAmount = taxedWithIgv ? Money.Round(gross / divisor) : gross;
        var baseBefore = taxedWithIgv ? Money.Round(grossBeforeDiscount / divisor) : grossBeforeDiscount;
        var igv = 0m;
        if (line.TaxType == TaxType.Taxed)
        {
            igv = taxedWithIgv ? gross - baseAmount : Money.Round(baseAmount * igvRate);
        }

        var total = baseAmount + igv;

        return new LineAmounts
        {
            Quantity = line.Quantity,
            UnitPrice = line.UnitPrice,
            Discount = line.Discount,
            TaxType = line.TaxType,
            AffectationCode = code,
            Base = baseAmount,
            Igv = igv,
            Total = total,
            UnitValue = Money.RoundUnit(line.UnitPrice / divisor),
            ReferenceUnitPrice = ReferencePrice(line, total, pricesIncludeIgv, igvRate),
            BaseBeforeDiscount = baseBefore,
            BaseDiscount = baseBefore - baseAmount
        };
    }

    public static DocumentTotals Totals(IReadOnlyCollection<LineAmounts> lines)
    {
        var taxable = Sum(lines, TaxType.Taxed);
        var exempt = Sum(lines, TaxType.Exempt);
        var unaffected = Sum(lines, TaxType.Unaffected);
        var igv = lines.Where(l => l.TaxType != TaxType.Free).Sum(l => l.Igv);
        var total = taxable + exempt + unaffected + igv;

        return new DocumentTotals
        {
            TaxableAmount = taxable,
            ExemptAmount = exempt,
            UnaffectedAmount = unaffected,
            IgvAmount = igv,
            FreeAmount = Sum(lines, TaxType.Free),
            FreeIgvAmount = lines.Where(l => l.TaxType == TaxType.Free).Sum(l => l.Igv),
            LineExtensionAmount = taxable + exempt + unaffected,
            TaxInclusiveAmount = total,
            TotalAmount = total
        };
    }

    private static decimal Sum(IEnumerable<LineAmounts> lines, TaxType type) => lines.Where(l => l.TaxType == type).Sum(l => l.Base);

    private static decimal ReferencePrice(LineInput line, decimal total, bool pricesIncludeIgv, decimal igvRate)
    {
        if (line.Discount > 0m)
        {
            return Money.RoundUnit(total / line.Quantity);
        }

        return line.TaxType == TaxType.Taxed && !pricesIncludeIgv
            ? Money.RoundUnit(line.UnitPrice * (1m + igvRate))
            : line.UnitPrice;
    }

    private static LineAmounts CalculateFree(LineInput line, string code, decimal igvRate)
    {
        var baseBefore = Money.Round(line.Quantity * line.UnitPrice);
        var baseAmount = Money.Round((line.Quantity * line.UnitPrice) - line.Discount);
        return new LineAmounts
        {
            Quantity = line.Quantity,
            UnitPrice = line.UnitPrice,
            Discount = line.Discount,
            TaxType = TaxType.Free,
            AffectationCode = code,
            Base = baseAmount,
            Igv = FreeOperationConvention.ReferentialIgv(baseAmount, code, igvRate),
            Total = 0m,
            UnitValue = FreeOperationConvention.UnitValue,
            ReferenceUnitPrice = Money.RoundUnit(line.UnitPrice),
            BaseBeforeDiscount = baseBefore,
            BaseDiscount = baseBefore - baseAmount
        };
    }
}
