using System.Xml;
using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Documents;
using SunatBilling.Domain.Documents;
using SunatBilling.Infrastructure.Xml;

namespace SunatBilling.UnitTests;

public class EstablishmentCodeTests
{
    [Theory]
    [InlineData("AV. DE PRUEBA 123", true)]
    [InlineData("av de  prueba 123", true)]
    [InlineData("Av. de Prueba 123, Breña, Lima", true)]
    [InlineData("AV. DE PRUEBA 1234", false)]
    [InlineData("AV. DE PRUEBA", false)]
    [InlineData("AV. DE PRUEBA 123 INT 2", false)]
    [InlineData("AV. LARCO 500, MIRAFLORES", false)]
    public void IsFiscalAddress_ComparesWordsAndAllowsDistrictAndRegion(string address, bool expected) =>
        EstablishmentCodes.IsFiscalAddress(address, "AV. DE PRUEBA 123", null, "BREÑA", "LIMA", "LIMA").Should().Be(expected);

    [Theory]
    [InlineData("AV. UNO N\u00BA 123", "AV. UNO N\u00B0 123")]
    [InlineData("AV. UNO N\u00BA123", "av. uno n 123")]
    [InlineData("AV. UNO N.\u00BA 123", "AV UNO N\u00B0123")]
    public void IsFiscalAddress_OrdinalAndDegreeSigns_AreTheSame(string fiscal, string typed)
    {
        EstablishmentCodes.IsFiscalAddress(typed, fiscal).Should().BeTrue();
        EstablishmentCodes.IsSameAddress(typed, fiscal).Should().BeTrue();
    }

    [Theory]
    [InlineData("0000", "AV. LARCO 500", true)]
    [InlineData("0000", "Av. de Prueba 123", false)]
    [InlineData("0000", null, false)]
    [InlineData("0001", "AV. LARCO 500", false)]
    public void For_BranchAwayFromTheFiscalAddressOn0000_Warns(string code, string? address, bool warns)
    {
        var content = TestData.Content() with { EstablishmentCode = code, Branch = new Branch("SEDE", address) };

        var warnings = BranchWarnings.For(content, TestData.Issuer);

        (warnings?.Single().Code == BranchWarnings.MissingCode).Should().Be(warns);
    }

    [Theory]
    [InlineData("01")]
    [InlineData("03")]
    [InlineData("07")]
    [InlineData("08")]
    public void Generate_AnnexEstablishment_GoesToTheIssuerAddressTypeCode(string type)
    {
        var xml = new UblGenerator().Generate(TestData.Content(type) with { EstablishmentCode = "0001" }, TestData.Issuer);

        var code = (XmlElement)xml.GetElementsByTagName("cbc:AddressTypeCode").Cast<XmlNode>().Single();
        code.InnerText.Should().Be("0001");
        // The address itself stays the fiscal one
        code.ParentNode!.InnerText.Should().Contain("AV. DE PRUEBA 123");
    }

    [Theory]
    [InlineData("1")]
    [InlineData("00001")]
    [InlineData("ABCD")]
    [InlineData("")]
    [InlineData("0001\n")]
    public void Validate_BadBranchEstablishmentCode_IsRejected(string code) =>
        new BranchRequestValidator().Validate(new BranchRequest("SEDE", null, code))
            .Errors.Select(e => e.ErrorCode).Should().Equal("Document.Branch.EstablishmentCode.Invalid");

    [Theory]
    [InlineData(null, "0001", true)]
    [InlineData("0001", null, true)]
    [InlineData("0001", "0001", true)]
    [InlineData("0002", "0001", false)]
    public void Validate_TwoEstablishmentCodes_MustAgree(string? top, string? branch, bool expected)
    {
        var command = new IssueInvoiceCommand { EstablishmentCode = top, Branch = new BranchRequest("SEDE", null, branch) };

        var errors = new IssueInvoiceCommandValidator().Validate(command).Errors;

        errors.Any(e => e.ErrorCode == "Document.Branch.EstablishmentCode.Mismatch").Should().Be(!expected);
    }

    // Older requests must keep the same hash, or their retries would conflict
    [Fact]
    public void Serialize_BranchWithoutCode_LeavesThePropertyOut()
    {
        Json.Serialize(new BranchRequest("SEDE", "AV 1")).Should().Be(/*lang=json,strict*/ """{"name":"SEDE","address":"AV 1"}""");
        Json.Serialize(new BranchRequest("SEDE", null, "0001")).Should().Contain("\"establishmentCode\":\"0001\"");
    }
}
