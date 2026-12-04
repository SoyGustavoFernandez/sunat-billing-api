using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Options;
using SunatBilling.Domain.Documents;
using SunatBilling.Domain.Enums;
using SunatBilling.Domain.Taxes;

namespace SunatBilling.UnitTests;

internal static class TestData
{
    public static readonly Issuer Issuer = new(
        "20000000001", "EMPRESA DE PRUEBA S.A.C.", "BOTICA DE PRUEBA", "150101", "LIMA", "LIMA", "LIMA", null, "AV. DE PRUEBA 123");

    public static IOptions<ConsultationUrlOptions> UrlPolicy(bool allowHttp = false) =>
        Options.Create(new ConsultationUrlOptions { AllowHttp = allowHttp });

    public static DocumentContent Content(string documentType = "01")
    {
        var amounts = new[]
        {
            TaxCalculator.Calculate(new LineInput(2m, 59m, 0m, TaxType.Taxed), true, 0.18m),
            TaxCalculator.Calculate(new LineInput(1m, 12m, 0m, TaxType.Free), true, 0.18m)
        };
        return new DocumentContent
        {
            DocumentType = documentType,
            Series = "F001",
            Number = 1,
            IssueDate = new DateOnly(2026, 12, 3),
            IssueTime = new TimeOnly(10, 15),
            Currency = "PEN",
            EstablishmentCode = "0000",
            PricesIncludeIgv = true,
            IgvRate = 0.18m,
            Customer = new Customer("6", "20123456786", "CLIENTE FICTICIO S.A.C.", null),
            Lines = amounts.Select(a => new DocumentLine { Description = "PRODUCTO & PRUEBA <A>", UnitCode = "NIU", Amounts = a }).ToList(),
            Totals = TaxCalculator.Totals(amounts),
            Note = DocumentTypes.IsNote(documentType) ? new NoteInfo("01", "F001", 1, "01", "ANULACION") : null
        };
    }

    public static X509Certificate2 Certificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=TEST, OU=20000000001", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }
}
