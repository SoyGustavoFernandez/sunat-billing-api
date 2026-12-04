using System.Globalization;
using System.Xml;
using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Documents;
using SunatBilling.Domain.Documents;
using SunatBilling.Domain.Sunat;
using SunatBilling.Infrastructure.Xml;

namespace SunatBilling.UnitTests;

public class IdentifierAndNoteTests
{
    private static string[] Values(XmlDocument xml, string path) => xml.SelectNodes(path)!.Cast<XmlNode>().Select(n => n.InnerText).ToArray();

    [Theory]
    [InlineData(1, "F001-1")]
    [InlineData(125, "F001-125")]
    [InlineData(99_999_999, "F001-99999999")]
    public void Format_AnyNumber_HasNoLeadingZeros(int number, string expected) =>
        DocumentNumbers.Format("F001", number).Should().Be(expected);

    [Fact]
    public void Generate_Note_WritesTheSameIdentifierEverywhere()
    {
        var content = TestData.Content("07") with { Number = 7, Note = new NoteInfo("01", "F001", 3, "07", "DEVOLUCION") };

        var xml = new UblGenerator().Generate(content, TestData.Issuer);

        Values(xml, "/*/*[local-name()='ID']").Should().Equal("F001-7");
        Values(xml, "//*[local-name()='ReferenceID']").Should().Equal("F001-3");
        Values(xml, "//*[local-name()='InvoiceDocumentReference']/*[local-name()='ID']").Should().Equal("F001-3");
        SunatFileNames.Document(TestData.Issuer.Ruc, "07", "F001", 7).Should().EndWith("-F001-7");
        QrContent.Build(TestData.Issuer.Ruc, content, "d").Should().Contain("|07|F001|7|");
    }

    private static DocumentContent WithInstallments(string type) =>
        TestData.Content(type) with { Installments = [new Installment(18m, new DateOnly(2027, 1, 4)), new Installment(100m, new DateOnly(2027, 2, 4))] };

    [Fact]
    public void Generate_CreditNoteWithInstallments_WritesPaymentTermsBeforeTheTaxTotal()
    {
        var xml = new UblGenerator().Generate(WithInstallments("07"), TestData.Issuer);

        Values(xml, "//*[local-name()='PaymentTerms']/*[local-name()='PaymentMeansID']").Should().Equal("Credito", "Cuota001", "Cuota002");
        Values(xml, "//*[local-name()='PaymentTerms']/*[local-name()='Amount']").Should().Equal("118.00", "18.00", "100.00");
        var names = xml.DocumentElement!.ChildNodes.Cast<XmlNode>().Select(n => n.LocalName).ToList();
        names.LastIndexOf("PaymentTerms").Should().BeLessThan(names.IndexOf("TaxTotal"));
        names.IndexOf("PaymentTerms").Should().BeGreaterThan(names.IndexOf("AccountingCustomerParty"));
    }

    [Theory]
    [InlineData("07")]
    [InlineData("08")]
    [InlineData("03")]
    public void Generate_NotesAndReceiptsWithoutInstallments_HaveNoPaymentTerms(string type)
    {
        var xml = new UblGenerator().Generate(TestData.Content(type), TestData.Issuer);

        Values(xml, "//*[local-name()='PaymentTerms']").Should().BeEmpty();
    }

    private static IssueCreditNoteCommand Correction() => new()
    {
        ExternalId = "nc13-1",
        Series = "F001",
        IssueDate = new DateOnly(2026, 12, 3),
        AffectedDocument = new AffectedDocumentRequest("01", "F001", 1),
        ReasonCode = "13",
        Reason = "NUEVAS CUOTAS",
        PaymentTerms = new PaymentTermsRequest("credit", [new InstallmentRequest(10m, new DateOnly(2027, 1, 4))])
    };

    private static IEnumerable<string> Codes(IssueCreditNoteCommand command) =>
        new IssueCreditNoteCommandValidator().Validate(command).Errors.Select(e => e.ErrorCode);

    [Fact]
    public void Validate_InstallmentCorrection_NeedsNoLines() => Codes(Correction()).Should().BeEmpty();

    [Fact]
    public void Validate_InstallmentCorrectionWithoutTerms_IsRejected()
    {
        Codes(Correction() with { PaymentTerms = null }).Should().Contain("Document.PaymentTerms.Invalid");
        Codes(Correction() with { PaymentTerms = new PaymentTermsRequest("cash", null) }).Should().Contain("Document.PaymentTerms.Invalid");
        Codes(Correction() with { PaymentTerms = new PaymentTermsRequest("credit", []) }).Should().Contain("Document.PaymentTerms.Invalid");
        Codes(Correction() with { PaymentTerms = new PaymentTermsRequest("credit", [null!]) }).Should().Contain("Document.PaymentTerms.Invalid");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.001")]
    public void Validate_InstallmentCorrectionWithBadAmount_IsRejected(string amount)
    {
        var installment = new InstallmentRequest(decimal.Parse(amount, CultureInfo.InvariantCulture), new DateOnly(2027, 1, 4));

        Codes(Correction() with { PaymentTerms = new PaymentTermsRequest("credit", [installment]) }).Should().Contain("Document.PaymentTerms.Invalid");
    }

    [Fact]
    public void Validate_InstallmentCorrectionWithLinesOrOnAReceipt_IsRejected()
    {
        var lines = new[] { new LineRequest { Description = "ITEM", Quantity = 1m, UnitPrice = 1m } };

        Codes(Correction() with { Lines = lines }).Should().Contain("Document.Lines.NotAllowed");
        Codes(Correction() with { Series = "B001", AffectedDocument = new AffectedDocumentRequest("03", "B001", 1) })
            .Should().Contain("Document.Affected.NotInvoice");
    }

    [Fact]
    public void Validate_TermsOnAnyOtherNote_AreRejected()
    {
        var lines = new[] { new LineRequest { Description = "ITEM", Quantity = 1m, UnitPrice = 1m } };
        var other = Correction() with { ReasonCode = "07", PricesIncludeIgv = true, Lines = lines };
        var debit = new IssueDebitNoteCommand
        {
            ExternalId = "nd",
            Series = "F001",
            IssueDate = other.IssueDate,
            AffectedDocument = other.AffectedDocument,
            ReasonCode = "02",
            Reason = "AUMENTO",
            PricesIncludeIgv = true,
            Lines = lines,
            PaymentTerms = other.PaymentTerms
        };

        Codes(other).Should().Contain("Document.PaymentTerms.NotAllowed");
        new IssueDebitNoteCommandValidator().Validate(debit).Errors.Select(e => e.ErrorCode).Should().Equal("Document.PaymentTerms.NotAllowed");
    }

    // Notes stored before paymentTerms existed must keep the same hash, or their retries would conflict
    [Fact]
    public void Serialize_NoteWithoutTerms_LeavesThePropertyOut() =>
        Json.Serialize(Correction() with { PaymentTerms = null }).Should().NotContain("paymentTerms");
}
