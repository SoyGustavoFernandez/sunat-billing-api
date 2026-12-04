using SunatBilling.Application.Features.Documents;
using SunatBilling.Application.Features.Tenants;
using SunatBilling.Application.Features.Voids;

namespace SunatBilling.UnitTests;

public class SingleLineFieldTests
{
    public static TheoryData<string> Breaks() => ["A\nBC", "A\rBC", "A\r\nBC", "A\tBC", "ABC\n", "A" + (char)0x2028 + "BC", "A" + (char)0x7F + "BC"];

    private static IssueInvoiceCommand Invoice(
        string name = "CLIENTE", string? address = null, string description = "ITEM", string? code = null) => new()
        {
            ExternalId = "v",
            DocumentType = "01",
            Series = "F001",
            IssueDate = new DateOnly(2026, 12, 4),
            PricesIncludeIgv = true,
            Customer = new CustomerRequest("6", "20123456786", name, address),
            Lines = [new LineRequest { Description = description, Code = code, Quantity = 1m, UnitPrice = 10m }]
        };

    private static IEnumerable<string> Codes(IssueInvoiceCommand command) =>
        new IssueInvoiceCommandValidator().Validate(command).Errors.Select(e => e.ErrorCode);

    private static RegisterTenantCommand Tenant(
        string legalName = "EMPRESA", string? tradeName = null, string department = "LIMA", string province = "LIMA",
        string district = "LIMA", string? urbanization = null, string addressLine = "AV. UNO 1", string user = "MODDATOS") => new(
            "20000000001",
            legalName,
            tradeName,
            new AddressInput("150101", department, province, district, urbanization, addressLine, null),
            new SolInput(user, "clave"),
            new CertificateInput("AAAA", "p"));

    private static IEnumerable<string> Codes(RegisterTenantCommand command) =>
        new RegisterTenantCommandValidator(TestData.UrlPolicy()).Validate(command).Errors.Select(e => e.ErrorCode);

    [Theory]
    [MemberData(nameof(Breaks))]
    public void Validate_DocumentTextWithALineBreakOrControl_IsRejected(string value)
    {
        Codes(Invoice(name: value)).Should().Equal("Document.Customer.Name.Invalid");
        Codes(Invoice(address: value)).Should().Equal("Document.Customer.Address.Invalid");
        Codes(Invoice(description: value)).Should().Equal("Document.Line.Description.Invalid");
        Codes(Invoice(code: value)).Should().Equal("Document.Line.Code.Invalid");
    }

    [Theory]
    [MemberData(nameof(Breaks))]
    public void Validate_NoteAndVoidReasonsWithALineBreak_AreRejected(string value)
    {
        var note = new IssueCreditNoteCommand
        {
            ExternalId = "n",
            Series = "F001",
            IssueDate = new DateOnly(2026, 12, 4),
            AffectedDocument = new AffectedDocumentRequest("01", "F001", 1),
            ReasonCode = "01",
            Reason = value,
            PricesIncludeIgv = true,
            Lines = [new LineRequest { Description = "ITEM", Quantity = 1m, UnitPrice = 1m }]
        };
        var voided = new VoidDocumentsCommand { ExternalId = "v", Documents = [new VoidItemRequest(Guid.NewGuid(), value)] };

        new IssueCreditNoteCommandValidator().Validate(note).Errors.Select(e => e.ErrorCode).Should().Equal("Document.Reason.Invalid");
        new VoidDocumentsCommandValidator().Validate(voided).Errors.Select(e => e.ErrorCode).Should().Equal("Void.Reason.Invalid");
    }

    [Theory]
    [MemberData(nameof(Breaks))]
    public void Validate_IssuerTextWithALineBreak_IsRejected(string value)
    {
        Codes(Tenant(legalName: value)).Should().Contain("Tenant.LegalName.Invalid");
        Codes(Tenant(tradeName: value)).Should().Contain("Tenant.TradeName.Invalid");
        Codes(Tenant(department: value)).Should().Contain("Tenant.Address.Department.Invalid");
        Codes(Tenant(province: value)).Should().Contain("Tenant.Address.Province.Invalid");
        Codes(Tenant(district: value)).Should().Contain("Tenant.Address.District.Invalid");
        Codes(Tenant(urbanization: value)).Should().Contain("Tenant.Address.Urbanization.Invalid");
        Codes(Tenant(addressLine: value)).Should().Contain("Tenant.Address.AddressLine.Invalid");
        Codes(Tenant(user: value)).Should().Contain("Tenant.Sol.User.Invalid");
    }

    [Theory]
    [InlineData("A")]
    [InlineData("AB")]
    [InlineData("  AB  ")]
    [InlineData("-")]
    public void Validate_NamesShorterThanSunatAccepts_AreRejected(string value)
    {
        Codes(Invoice(name: value)).Should().Equal("Document.Customer.Name.Invalid");
        Codes(Tenant(legalName: value)).Should().Contain("Tenant.LegalName.Invalid");
        Codes(Tenant(tradeName: value)).Should().Contain("Tenant.TradeName.Invalid");
        Codes(Tenant(addressLine: value)).Should().Contain("Tenant.Address.AddressLine.Invalid");
    }

    [Fact]
    public void Validate_TextAtTheSunatLimits_IsAccepted()
    {
        Codes(Invoice(name: "ABC", description: "A", address: "A", code: "A")).Should().BeEmpty();
        Codes(Tenant("ABC", "   ", new string('D', 30), new string('P', 30), new string('T', 30), new string('U', 25), "ABC"))
            .Should().NotContain(c => c.StartsWith("Tenant.Address", StringComparison.Ordinal) || c.EndsWith("Name.Invalid", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_AddressPartsLongerThanSunatAccepts_AreRejected() =>
        Codes(Tenant(department: new string('D', 31), province: new string('P', 31), district: new string('T', 31), urbanization: new string('U', 26)))
            .Should().Contain(
            [
                "Tenant.Address.Department.Invalid", "Tenant.Address.Province.Invalid",
                "Tenant.Address.District.Invalid", "Tenant.Address.Urbanization.Invalid"
            ]);

    [Fact]
    public void Validate_HugeInstallments_AreRejectedInsteadOfOverflowing()
    {
        var installment = new InstallmentRequest(decimal.MaxValue, new DateOnly(2027, 1, 4));

        Codes(Invoice() with { PaymentTerms = new PaymentTermsRequest("credit", [installment, installment]) })
            .Should().Equal("Document.PaymentTerms.Invalid");
    }

    [Fact]
    public void Validate_EveryRuleOfAChain_AnswersWithTheFieldCode()
    {
        Codes(Invoice(name: string.Empty)).Should().NotBeEmpty().And.OnlyContain(c => c == "Document.Customer.Name.Invalid");
        Codes(Invoice(name: new string('N', 201))).Should().Equal("Document.Customer.Name.Invalid");
        Codes(Tenant(legalName: new string('N', 201))).Should().Contain("Tenant.LegalName.Invalid")
            .And.NotContain(c => c.EndsWith("Validator", StringComparison.Ordinal));
    }
}
