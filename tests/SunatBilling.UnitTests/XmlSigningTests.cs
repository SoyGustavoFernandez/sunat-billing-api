using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Domain.Enums;
using SunatBilling.Infrastructure.Xml;

namespace SunatBilling.UnitTests;

public class XmlSigningTests
{
    private readonly UblGenerator _generator = new();

    [Theory]
    [InlineData("01", "Invoice")]
    [InlineData("07", "CreditNote")]
    [InlineData("08", "DebitNote")]
    public void Generate_ByDocumentType_UsesTheUblRoot(string documentType, string root)
    {
        var xml = _generator.Generate(TestData.Content(documentType), TestData.Issuer);

        xml.DocumentElement!.LocalName.Should().Be(root);
        xml.DocumentElement.NamespaceURI.Should().Be($"urn:oasis:names:specification:ubl:schema:xsd:{root}-2");
    }

    [Theory]
    [InlineData(VoidBatchKind.RA, "VoidedDocuments")]
    [InlineData(VoidBatchKind.RC, "SummaryDocuments")]
    public void GenerateVoid_ByKind_UsesTheSunatRoot(VoidBatchKind kind, string root)
    {
        var content = new VoidContent(
            kind, $"{kind}-20261203-1", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 3), [new VoidLine(TestData.Content(), "ERROR")]);

        var xml = _generator.GenerateVoid(content, TestData.Issuer);

        xml.DocumentElement!.LocalName.Should().Be(root);
    }

    [Theory]
    [InlineData("RsaSha256", "Sha256", "Exclusive")]
    [InlineData("RsaSha1", "Sha1", "Inclusive")]
    public void Sign_AnyConfiguredAlgorithm_ProducesAVerifiableSignatureInsideTheExtension(string signature, string digest, string canonicalization)
    {
        using var certificate = TestData.Certificate();
        var signer = new XmlSigner(Options.Create(new SignatureOptions
        {
            SignatureAlgorithm = signature,
            DigestAlgorithm = digest,
            Canonicalization = canonicalization
        }));

        var signed = signer.Sign(_generator.Generate(TestData.Content(), TestData.Issuer), certificate);

        var loaded = Load(signed.Content);
        var element = (XmlElement)loaded.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!;
        element.ParentNode!.LocalName.Should().Be("ExtensionContent");
        var verifier = new SignedXml(loaded);
        verifier.LoadXml(element);
        verifier.CheckSignature(certificate, verifySignatureOnly: true).Should().BeTrue();
        signed.DigestValue.Should().NotBeNullOrEmpty();
        Encoding.UTF8.GetString(signed.Content).Should().Contain(signed.DigestValue);
    }

    [Fact]
    public void Sign_ContentAlteredAfterwards_FailsVerification()
    {
        using var certificate = TestData.Certificate();
        var signer = new XmlSigner(Options.Create(new SignatureOptions()));
        var signed = signer.Sign(_generator.Generate(TestData.Content(), TestData.Issuer), certificate);

        var altered = Load(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(signed.Content).Replace(">118.00<", ">119.00<")));
        var verifier = new SignedXml(altered);
        verifier.LoadXml((XmlElement)altered.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!);

        verifier.CheckSignature(certificate, verifySignatureOnly: true).Should().BeFalse();
    }

    private static XmlDocument Load(byte[] content)
    {
        var document = new XmlDocument { PreserveWhitespace = true };
        document.Load(new MemoryStream(content));
        return document;
    }
}
