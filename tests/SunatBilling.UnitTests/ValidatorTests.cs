using System.Globalization;
using FluentValidation;
using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Documents;
using SunatBilling.Application.Features.Tenants;
using SunatBilling.Application.Features.Voids;
using SunatBilling.Application.Features.Webhooks;

namespace SunatBilling.UnitTests;

public class ValidatorTests
{
    private static LineRequest Line() => new() { Description = "ITEM", Quantity = 1m, UnitPrice = 10m };

    private static IssueInvoiceCommand Invoice() => new()
    {
        ExternalId = "sale-1",
        DocumentType = "01",
        Series = "F001",
        IssueDate = new DateOnly(2026, 12, 3),
        PricesIncludeIgv = true,
        Customer = new CustomerRequest("6", "20123456786", "CLIENTE FICTICIO", null),
        Lines = [Line()]
    };

    private static IEnumerable<string> Codes<T>(IValidator<T> validator, T command) =>
        validator.Validate(command).Errors.Select(e => e.ErrorCode);

    private static IEnumerable<string> Codes(IssueInvoiceCommand command) => Codes(new IssueInvoiceCommandValidator(), command);

    private static decimal D(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    [Fact]
    public void Validate_CorrectInvoice_HasNoErrors() => Codes(Invoice()).Should().BeEmpty();

    [Theory]
    [InlineData("F001\n")]
    [InlineData("f001")]
    [InlineData("B001")]
    [InlineData("F01")]
    [InlineData("F0011")]
    [InlineData("F00'")]
    public void Validate_BadSeries_IsRejected(string series) =>
        Codes(Invoice() with { Series = series }).Should().Contain("Document.Series.Invalid");

    [Fact]
    public void Validate_TrailingNewLineInFixedWidthCodes_IsRejected()
    {
        var command = Invoice() with
        {
            EstablishmentCode = "0000\n",
            Lines = [Line() with { UnitCode = "NIU\n", SunatProductCode = "12345678\n" }]
        };

        Codes(command).Should().Contain(
            ["Document.EstablishmentCode.Invalid", "Document.Line.UnitCode.Invalid", "Document.Line.SunatProductCode.Invalid"]);
    }

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x0001)]
    [InlineData(0x001B)]
    [InlineData(0xFFFF)]
    [InlineData(0xD800)]
    public void Validate_CharactersThatXmlCanNotCarry_AreRejected(int codePoint)
    {
        var bad = ((char)codePoint).ToString();
        var command = Invoice() with
        {
            Customer = new CustomerRequest("6", "20123456786", "CLIENTE" + bad, "AV" + bad),
            Lines = [Line() with { Description = "ITEM" + bad, Code = "C" + bad }]
        };

        Codes(command).Should().Contain(
            ["Document.Customer.Name.Invalid", "Document.Customer.Address.Invalid", "Document.Line.Description.Invalid", "Document.Line.Code.Invalid"]);
    }

    [Fact]
    public void Validate_Emoji_IsAccepted() =>
        Codes(Invoice() with { Lines = [Line() with { Description = "A B C \U0001F48A ñ" }] }).Should().BeEmpty();

    [Theory]
    [InlineData("0.0000000001", "1", "0")]
    [InlineData("0.001", "0.001", "0")]
    [InlineData("1", "10", "9.999")]
    public void Validate_LineWorthLessThanOneCent_IsRejected(string quantity, string price, string discount)
    {
        var line = Line() with { Quantity = D(quantity), UnitPrice = D(price), Discount = D(discount) };

        Codes(Invoice() with { Lines = [line] }).Should().Contain("Document.Line.Amount.NotPositive");
    }

    [Fact]
    public void Validate_AmountsThatDoNotFitTheDatabase_AreRejected()
    {
        var huge = Line() with { Quantity = 999_999_999m, UnitPrice = 999_999_999m };
        var half = Line() with { Quantity = 1000m, UnitPrice = 600_000_000m };

        Codes(Invoice() with { Lines = [huge] }).Should().Contain("Document.Total.TooLarge");
        Codes(Invoice() with { Lines = [half, half] }).Should().Contain("Document.Total.TooLarge");
    }

    [Fact]
    public void Validate_NullInstallment_IsReportedInsteadOfThrowing()
    {
        var command = Invoice() with { PaymentTerms = new PaymentTermsRequest("credit", [null!]) };

        Codes(command).Should().Contain("Document.PaymentTerms.Invalid");
    }

    [Theory]
    [InlineData("-1", "10")]
    [InlineData("0", "10")]
    [InlineData("1", "0")]
    [InlineData("1", "-0.01")]
    [InlineData("1.00000000001", "10")]
    public void Validate_BadQuantityOrPrice_IsRejected(string quantity, string price)
    {
        var line = Line() with { Quantity = D(quantity), UnitPrice = D(price) };

        Codes(Invoice() with { Lines = [line] }).Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("taxed", "11", null)]
    [InlineData("free", "10", null)]
    [InlineData("free", "17", null)]
    [InlineData("free", null, "1")]
    [InlineData("TAXED", null, null)]
    [InlineData("taxed", null, "10")]
    [InlineData("taxed", null, "-1")]
    public void Validate_InconsistentAffectationOrDiscount_IsRejected(string taxType, string? code, string? discount)
    {
        var line = Line() with { TaxType = taxType, AffectationCode = code, Discount = discount is null ? null : D(discount) };

        Codes(Invoice() with { Lines = [line] }).Should().NotBeEmpty();
    }

    [Fact]
    public void Validate_LineLimits_AreEnforced()
    {
        Codes(Invoice() with { Lines = Enumerable.Repeat(Line(), 500).ToList() }).Should().BeEmpty();
        Codes(Invoice() with { Lines = Enumerable.Repeat(Line(), 501).ToList() }).Should().Contain("Document.Lines.TooMany");
        Codes(Invoice() with { Lines = [] }).Should().Contain("Document.Lines.Empty");
        Codes(Invoice() with { Lines = [null!] }).Should().Contain("Document.Lines.Empty");
    }

    [Theory]
    [InlineData("01", "1", "12345678")]
    [InlineData("01", "6", "20123456789")]
    [InlineData("03", "1", "1234567")]
    [InlineData("03", "9", "123")]
    [InlineData("03", "4", "AB 12")]
    public void Validate_BadCustomerIdentity_IsRejected(string documentType, string type, string number)
    {
        var command = Invoice() with
        {
            DocumentType = documentType,
            Series = documentType == "01" ? "F001" : "B001",
            Customer = new CustomerRequest(type, number, "NOMBRE", null)
        };

        Codes(command).Should().NotBeEmpty();
    }

    [Fact]
    public void Validate_NoteVoidWebhookAndTenantInput_RejectsInvalidValues()
    {
        var note = new IssueCreditNoteCommand
        {
            ExternalId = "n-1",
            Series = "F001",
            IssueDate = new DateOnly(2026, 12, 3),
            PricesIncludeIgv = true,
            AffectedDocument = new AffectedDocumentRequest("01", "F001", 1),
            ReasonCode = "04",
            Reason = "MOTIVO" + (char)1,
            Lines = [Line()]
        };
        Codes(new IssueCreditNoteCommandValidator(), note).Should().Contain(["Document.ReasonCode.Invalid", "Document.Reason.Invalid"]);
        Codes(new IssueDebitNoteCommandValidator(), new IssueDebitNoteCommand()).Should().NotBeEmpty();

        var id = Guid.NewGuid();
        var voids = new VoidDocumentsCommandValidator();
        static VoidDocumentsCommand Void(params VoidItemRequest[] items)
        {
            return new() { ExternalId = "v", Documents = items };
        }

        Codes(voids, Void(new VoidItemRequest(id, "MAL" + (char)2))).Should().Contain("Void.Reason.Invalid");
        Codes(voids, Void(new VoidItemRequest(id, "  a  "))).Should().Contain("Void.Reason.Invalid");
        Codes(voids, Void(new VoidItemRequest(id, "ERROR"), new VoidItemRequest(id, "ERROR"))).Should().Contain("Void.Documents.Invalid");
        Codes(new CreateWebhookCommandValidator(), new CreateWebhookCommand("https://a.pe", ["x"])).Should().Contain("Webhook.Events.Invalid");

        var tenant = new RegisterTenantCommand(
            "20123456786",
            "EMPRESA" + (char)1,
            null,
            new AddressInput("150101\n", "LIMA", "LIMA", "LIMA", null, "AV", "0000"),
            new SolInput("MODDATOS", "x"),
            new CertificateInput("AAAA", "x"));
        Codes(new RegisterTenantCommandValidator(TestData.UrlPolicy()), tenant).Should().Contain(["Tenant.LegalName.Invalid", "Tenant.Address.Ubigeo.Invalid"]);
    }

    [Fact]
    public void OfRequest_SameValuesWithDifferentDecimalScale_GivesTheSameHash()
    {
        var one = Invoice() with { Lines = [Line() with { Quantity = 1m, UnitPrice = 0.5m }] };
        var other = Invoice() with { Lines = [Line() with { Quantity = 1.000m, UnitPrice = 0.50m }] };

        Hashing.OfRequest(other).Should().Equal(Hashing.OfRequest(one));
    }

    [Theory]
    [InlineData("20000000001", true)]
    [InlineData("20123456786", true)]
    [InlineData("20123456789", false)]
    [InlineData("2000000000", false)]
    [InlineData("2000000000a", false)]
    [InlineData(null, false)]
    public void IsValid_Ruc_ChecksTheModuloElevenDigit(string? ruc, bool expected) => RucValidator.IsValid(ruc).Should().Be(expected);
}
