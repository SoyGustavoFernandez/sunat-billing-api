using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using Microsoft.Extensions.Options;
using QRCoder;
using SunatBilling.Application.Abstractions;
using SunatBilling.Domain.Documents;
using SunatBilling.Domain.Enums;
using SunatBilling.Domain.Sunat;
using SunatBilling.Domain.Taxes;
using SunatBilling.Infrastructure.Pdf;
using SunatBilling.Infrastructure.Xml;
using UglyToad.PdfPig;

namespace SunatBilling.UnitTests;

public class SignatureAndPdfTests
{
    private static byte[] Sign(DocumentContent content, X509Certificate2 certificate) =>
        new XmlSigner(Options.Create(new SignatureOptions())).Sign(new UblGenerator().Generate(content, TestData.Issuer), certificate).Content;

    private static bool Verify(byte[] xml, X509Certificate2 certificate)
    {
        var document = new XmlDocument { PreserveWhitespace = true };
        document.Load(new MemoryStream(xml));
        var verifier = new SignedXml(document);
        verifier.LoadXml((XmlElement)document.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!);
        return verifier.CheckSignature(certificate, verifySignatureOnly: true);
    }

    private static DocumentContent WithDescription(string description)
    {
        var content = TestData.Content();
        return content with { Lines = [content.Lines[0] with { Description = description }, content.Lines[1]] };
    }

    [Fact]
    public void Sign_TextWithLineBreaksTabsAndEmoji_StillVerifiesFromTheStoredBytes()
    {
        using var certificate = TestData.Certificate();

        var signed = Sign(WithDescription("L1\r\nL2\nL3\rL4\t<>&\"' ñ \U0001F48A"), certificate);

        Verify(signed, certificate).Should().BeTrue();
    }

    [Theory]
    [InlineData(">118.00<", ">118.01<")]
    [InlineData(">20123456786<", ">20123456787<")]
    [InlineData("PRODUCTO", "PRODUCT0")]
    [InlineData("currencyID=\"PEN\"", "currencyID=\"USD\"")]
    [InlineData("</cbc:UBLVersionID>", "</cbc:UBLVersionID> ")]
    [InlineData("</Invoice>", "<cbc:Note xmlns:cbc=\"urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2\">x</cbc:Note></Invoice>")]
    public void Sign_AnyAlteration_BreaksTheSignature(string original, string replacement)
    {
        using var certificate = TestData.Certificate();
        var text = Encoding.UTF8.GetString(Sign(TestData.Content(), certificate));
        text.Should().Contain(original);

        var altered = Encoding.UTF8.GetBytes(text.Replace(original, replacement));

        Verify(altered, certificate).Should().BeFalse();
    }

    [Fact]
    public void Sign_VerifiedWithAnotherCertificate_Fails()
    {
        using var certificate = TestData.Certificate();
        using var other = TestData.Certificate();

        Verify(Sign(TestData.Content(), certificate), other).Should().BeFalse();
    }

    private static byte[] Render(DocumentContent content, string qr, string? watermark = null) =>
        new PdfRenderer(Options.Create(new PdfOptions()))
            .Render(new PrintableDocument(content, TestData.Issuer, "DIGEST+VALUE=", qr, watermark), PdfFormat.A4);

    private static DocumentContent Single(LineInput input, bool includeIgv)
    {
        var amounts = TaxCalculator.Calculate(input, includeIgv, 0.18m);
        return TestData.Content() with
        {
            PricesIncludeIgv = includeIgv,
            Lines = [new DocumentLine { Description = "ITEM", UnitCode = "NIU", Amounts = amounts }],
            Totals = TaxCalculator.Totals([amounts])
        };
    }

    private static string[] Words(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text).ToArray();
    }

    [Fact]
    public void Render_Document_EmbedsASquareQrOfTheExpectedContent()
    {
        var content = TestData.Content();
        var qr = QrContent.Build(TestData.Issuer.Ruc, content, "DIGEST+VALUE=");
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(qr, QRCodeGenerator.ECCLevel.Q, forceUtf8: true);

        using var document = PdfDocument.Open(Render(content, qr, "RECHAZADO"));
        var image = document.GetPage(1).GetImages().Should().ContainSingle().Subject;

        image.WidthInSamples.Should().Be(data.ModuleMatrix.Count * 8);
        image.HeightInSamples.Should().Be(image.WidthInSamples);
        image.BoundingBox.Width.Should().BeApproximately(99.2, 1);
    }

    [Theory]
    [InlineData(true, "0.5", "100", "0", "0.50", "50.00")]
    [InlineData(true, "59", "2", "5.90", "59.00", "112.10")]
    [InlineData(false, "100", "1", "0", "118.00", "118.00")]
    [InlineData(true, "0.10", "3", "0", "0.10", "0.30")]
    public void Render_Line_PrintsTheUnitPriceWithIgvAndTheAmountCharged(
        bool includeIgv, string price, string quantity, string discount, string printedPrice, string amount)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var input = new LineInput(decimal.Parse(quantity, culture), decimal.Parse(price, culture), decimal.Parse(discount, culture), TaxType.Taxed);

        var words = Words(Render(Single(input, includeIgv), "q"));

        words.Should().Contain(printedPrice).And.Contain(amount);
    }

    [Fact]
    public void Render_DiscountOnPricesWithIgv_PrintsTheDiscountThatWasGiven()
    {
        // 0.05 of discount derives a base discount of 0.04, which would print back as 0.05 or 0.04
        for (var cents = 1; cents <= 60; cents++)
        {
            var discount = cents / 100m;

            var words = Words(Render(Single(new LineInput(1m, 10m, discount, TaxType.Taxed), true), "q"));

            words.Should().Contain(discount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), $"discount {discount}");
        }
    }

    [Fact]
    public void Render_FiveHundredLines_ProducesSeveralPages()
    {
        var amounts = Enumerable.Range(0, 500).Select(_ => TaxCalculator.Calculate(new LineInput(1m, 1m, 0m, TaxType.Taxed), true, 0.18m)).ToList();
        var content = TestData.Content() with
        {
            Lines = amounts.Select(a => new DocumentLine { Description = new string('X', 500), UnitCode = "NIU", Amounts = a }).ToList(),
            Totals = TaxCalculator.Totals(amounts)
        };

        using var document = PdfDocument.Open(Render(content, "q"));

        document.NumberOfPages.Should().BeGreaterThan(5);
    }
}
