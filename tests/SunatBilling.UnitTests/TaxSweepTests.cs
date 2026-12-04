using System.Globalization;
using System.Xml;
using SunatBilling.Domain.Documents;
using SunatBilling.Domain.Enums;
using SunatBilling.Domain.Taxes;
using SunatBilling.Infrastructure.Xml;

namespace SunatBilling.UnitTests;

public class TaxSweepTests
{
    private const decimal Rate = 0.18m;

    [Fact]
    public void Calculate_EveryCentUpToTenThousandSolesWithIgv_TotalIsExactlyWhatWasCharged()
    {
        for (var cents = 1; cents <= 1_000_000; cents++)
        {
            var charged = cents / 100m;
            var line = TaxCalculator.Calculate(new LineInput(1m, charged, 0m, TaxType.Taxed), true, Rate);

            if (line.Total != charged || line.Base + line.Igv != charged || Math.Abs(line.Igv - (line.Base * Rate)) > 0.01m)
            {
                Assert.Fail($"{charged}: base {line.Base} igv {line.Igv} total {line.Total}");
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Generate_RandomMixedDocuments_XmlSumsSquareWithTheChargedAmount(int seed)
    {
        var random = new Random(seed);
        var generator = new UblGenerator();
        for (var run = 0; run < 150; run++)
        {
            var includeIgv = run % 2 == 0;
            var inputs = Enumerable.Range(0, random.Next(1, run % 10 == 0 ? 500 : 30)).Select(_ => RandomLine(random)).ToList();
            var amounts = inputs.Select(i => TaxCalculator.Calculate(i, includeIgv, Rate)).ToList();
            var content = Content(amounts, includeIgv);

            var xml = generator.Generate(content, TestData.Issuer);

            // What the till charges: price times quantity less discount, rounded per line
            if (includeIgv)
            {
                var charged = inputs.Where(i => i.TaxType != TaxType.Free)
                    .Sum(i => Math.Round((i.Quantity * i.UnitPrice) - i.Discount, 2, MidpointRounding.AwayFromZero));
                content.Totals.TotalAmount.Should().Be(charged, $"seed {seed} run {run}");
            }

            AssertXmlSquares(xml, content, $"seed {seed} run {run}");
        }
    }

    [Theory]
    [InlineData(TaxType.Taxed, "10", "1000")]
    [InlineData(TaxType.Exempt, "20", "9997")]
    [InlineData(TaxType.Unaffected, "30", "9998")]
    [InlineData(TaxType.Free, "15", "9996")]
    public void Generate_SingleAffectationWithFractionalQuantity_UsesItsCatalogCodes(TaxType type, string affectation, string scheme)
    {
        var amounts = new List<LineAmounts> { TaxCalculator.Calculate(new LineInput(0.375m, 33.3333m, 0m, type), true, Rate) };
        var content = Content(amounts, true);

        var xml = new UblGenerator().Generate(content, TestData.Issuer);

        Text(xml, "//*[local-name()='InvoiceLine']//*[local-name()='TaxExemptionReasonCode']").Should().Be(affectation);
        Text(xml, "/*/*[local-name()='TaxTotal']//*[local-name()='TaxScheme']/*[local-name()='ID']").Should().Be(scheme);
        Text(xml, "//*[local-name()='InvoicedQuantity']").Should().Be("0.375");
        AssertXmlSquares(xml, content, type.ToString());
    }

    private static LineInput RandomLine(Random random)
    {
        var type = (TaxType)random.Next(0, 4);
        var quantity = random.Next(0, 3) == 0 ? random.Next(1, 5000) / 1000m : random.Next(1, 40);
        var price = random.Next(0, 3) == 0 ? random.Next(100, 2_000_000) / 10000m : random.Next(10, 50000) / 100m;
        var gross = Math.Round(quantity * price, 2, MidpointRounding.AwayFromZero);
        if (gross < 0.10m)
        {
            quantity = 1m;
            price = 1.17m;
            gross = price;
        }

        var discount = type != TaxType.Free && random.Next(0, 4) == 0 ? Math.Floor(gross * random.Next(1, 90)) / 100m : 0m;
        return new LineInput(quantity, price, discount, type);
    }

    private static DocumentContent Content(List<LineAmounts> amounts, bool includeIgv) => TestData.Content() with
    {
        PricesIncludeIgv = includeIgv,
        Lines = amounts.Select(a => new DocumentLine { Description = "ITEM", UnitCode = "NIU", Amounts = a }).ToList(),
        Totals = TaxCalculator.Totals(amounts)
    };

    private static void AssertXmlSquares(XmlDocument xml, DocumentContent content, string because)
    {
        var payable = Number(xml, "//*[local-name()='LegalMonetaryTotal']/*[local-name()='PayableAmount']");
        var extension = Number(xml, "//*[local-name()='LegalMonetaryTotal']/*[local-name()='LineExtensionAmount']");
        var headerTax = Number(xml, "/*/*[local-name()='TaxTotal']/*[local-name()='TaxAmount']");
        var lines = xml.SelectNodes("//*[local-name()='InvoiceLine']")!.Cast<XmlNode>().ToList();
        var paying = lines.Where(l => Text(l, ".//*[local-name()='TaxScheme']/*[local-name()='ID']") != "9996").ToList();

        paying.Sum(l => Number(l, "./*[local-name()='LineExtensionAmount']")).Should().Be(extension, because);
        paying.Sum(l => Number(l, "./*[local-name()='TaxTotal']/*[local-name()='TaxAmount']")).Should().Be(headerTax, because);
        (extension + headerTax).Should().Be(payable, because);
        payable.Should().Be(content.Totals.TotalAmount, because);
        xml.SelectNodes("/*/*[local-name()='TaxTotal']/*[local-name()='TaxSubtotal']")!.Cast<XmlNode>()
            .Where(s => Text(s, ".//*[local-name()='TaxScheme']/*[local-name()='ID']") != "9996")
            .Sum(s => Number(s, "./*[local-name()='TaxableAmount']")).Should().Be(extension, because);

        foreach (var (line, amounts) in lines.Zip(content.Lines.Select(l => l.Amounts)))
        {
            if (amounts.TaxType == TaxType.Free)
            {
                continue;
            }

            // Unit value times quantity less the discount gives the line value, one cent of tolerance
            var unit = Number(line, "./*[local-name()='Price']/*[local-name()='PriceAmount']");
            var discount = line.SelectSingleNode("./*[local-name()='AllowanceCharge']/*[local-name()='Amount']") is { } node
                ? decimal.Parse(node.InnerText, CultureInfo.InvariantCulture)
                : 0m;
            Math.Abs((unit * amounts.Quantity) - discount - amounts.Base).Should().BeLessThanOrEqualTo(0.01m, because);
        }
    }

    private static string Text(XmlNode node, string path) => node.SelectSingleNode(path)!.InnerText;

    private static decimal Number(XmlNode node, string path) => decimal.Parse(Text(node, path), CultureInfo.InvariantCulture);
}
