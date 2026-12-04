using SunatBilling.Domain.Enums;
using SunatBilling.Domain.Taxes;

namespace SunatBilling.UnitTests;

public class TaxCalculatorTests
{
    private const decimal Rate = 0.18m;

    [Fact]
    public void Calculate_PriceWithIgv_KeepsTheChargedTotal()
    {
        var line = TaxCalculator.Calculate(new LineInput(3m, 10m, 0m, TaxType.Taxed), true, Rate);

        line.Base.Should().Be(25.42m);
        line.Igv.Should().Be(4.58m);
        line.Total.Should().Be(30.00m);
        line.UnitValue.Should().Be(8.4745762712m);
    }

    [Fact]
    public void Calculate_DiscountWithoutIgv_DiscountsTheBase()
    {
        var line = TaxCalculator.Calculate(new LineInput(2m, 100m, 20m, TaxType.Taxed), false, Rate);

        line.Base.Should().Be(180m);
        line.Igv.Should().Be(32.40m);
        line.BaseDiscount.Should().Be(20m);
        line.ReferenceUnitPrice.Should().Be(106.2m);
    }

    [Fact]
    public void Totals_MixedLines_LeavesGratuitousAmountsOutOfThePayable()
    {
        LineAmounts[] lines =
        [
            TaxCalculator.Calculate(new LineInput(2m, 59m, 0m, TaxType.Taxed), true, Rate),
            TaxCalculator.Calculate(new LineInput(3m, 10m, 0m, TaxType.Taxed), true, Rate),
            TaxCalculator.Calculate(new LineInput(4m, 7.5m, 0m, TaxType.Exempt), true, Rate),
            TaxCalculator.Calculate(new LineInput(1m, 15m, 0m, TaxType.Unaffected), true, Rate),
            TaxCalculator.Calculate(new LineInput(1m, 12m, 0m, TaxType.Free), true, Rate)
        ];

        var totals = TaxCalculator.Totals(lines);

        totals.TaxableAmount.Should().Be(125.42m);
        totals.IgvAmount.Should().Be(22.58m);
        totals.FreeAmount.Should().Be(12m);
        totals.FreeIgvAmount.Should().Be(2.16m);
        totals.TotalAmount.Should().Be(193m);
    }

    [Theory]
    [InlineData("148.00", "SON CIENTO CUARENTA Y OCHO CON 00/100 SOLES")]
    [InlineData("21001.50", "SON VEINTIUN MIL UNO CON 50/100 SOLES")]
    public void AmountInWords_Convert_WritesSpanishText(string amount, string expected)
    {
        var text = AmountInWords.Convert(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), "PEN");

        text.Should().Be(expected);
    }
}
