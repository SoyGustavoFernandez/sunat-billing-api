using System.Xml;
using SunatBilling.Application.Abstractions;
using SunatBilling.Domain.Documents;
using SunatBilling.Domain.Enums;
using SunatBilling.Domain.Taxes;
using SunatBilling.Infrastructure.Xml;

namespace SunatBilling.UnitTests;

public class UblGeneratorTests
{
    private readonly UblGenerator _generator = new();

    [Theory]
    [InlineData("01", "InvoiceLine", 1, "50.00")]
    [InlineData("07", "CreditNoteLine", 0, "47.50")]
    public void Generate_LineWithDiscount_UsesTheAllowanceOnlyOnInvoices(string documentType, string lineName, int allowances, string unitValue)
    {
        var amounts = TaxCalculator.Calculate(new LineInput(2m, 59m, 5.90m, TaxType.Taxed), true, 0.18m);
        var content = TestData.Content(documentType) with
        {
            Lines = [new DocumentLine { Description = "ITEM", UnitCode = "NIU", Amounts = amounts }],
            Totals = TaxCalculator.Totals([amounts])
        };

        var xml = _generator.Generate(content, TestData.Issuer);

        Select(xml, $"//*[local-name()='{lineName}']/*[local-name()='AllowanceCharge']").Count.Should().Be(allowances);
        Select(xml, $"//*[local-name()='{lineName}']/*[local-name()='Price']")[0]!.InnerText.Should().Be(unitValue);
    }

    [Fact]
    public void GenerateVoid_DailySummary_InformsTheIgvRate()
    {
        var content = new VoidContent(
            VoidBatchKind.RC, "RC-20261203-1", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 3), [new VoidLine(TestData.Content("03"), "ERROR")]);

        var xml = _generator.GenerateVoid(content, TestData.Issuer);

        Select(xml, "//*[local-name()='TaxCategory']/*[local-name()='Percent']")[0]!.InnerText.Should().Be("18.00");
    }

    private static XmlNodeList Select(XmlDocument xml, string path) => xml.SelectNodes(path)!;
}
