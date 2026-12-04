using SunatBilling.Application.Common;
using SunatBilling.Application.Features.Tenants;

namespace SunatBilling.UnitTests;

public class ConsultationUrlTests
{
    [Theory]
    [InlineData("https://botica.example/consulta")]
    [InlineData("HTTPS://botica.example:8443/consulta?ruc=20000000001&q=a%20b#top")]
    [InlineData("https://botica.example/@marca")]
    public void IsValid_HttpsAddress_IsAccepted(string url) => ConsultationUrlRule.IsValid(url, false).Should().BeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("botica.example/consulta")]
    [InlineData("/consulta")]
    [InlineData("https:botica.example")]
    [InlineData("https://")]
    [InlineData("ftp://botica.example")]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user@botica.example")]
    [InlineData("https://user:secret@botica.example/c")]
    [InlineData("https://@botica.example")]
    [InlineData(" https://botica.example")]
    [InlineData("https://botica.example/a b")]
    [InlineData("https://botica.example/c\n")]
    [InlineData("https://botica.example/\r\nSIN VALOR")]
    [InlineData("https://botica.example/\tc")]
    [InlineData("https://botica.example/\u0001")]
    [InlineData("https://botica.example/\u2028")]
    [InlineData("https://botica.example/\u202Ec")]
    [InlineData("https://b\u00F3tica.example")]
    [InlineData("https://botica.example\\@evil.example")]
    public void IsValid_UnsafeAddress_IsRejectedEvenWithHttpAllowed(string url) => ConsultationUrlRule.IsValid(url, true).Should().BeFalse();

    [Fact]
    public void IsValid_PlainHttp_OnlyWhenAllowed()
    {
        ConsultationUrlRule.IsValid("http://localhost:3000/consulta", true).Should().BeTrue();
        ConsultationUrlRule.IsValid("http://localhost:3000/consulta", false).Should().BeFalse();
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void IsValid_Length_IsCappedAt200(int length, bool expected)
    {
        const string prefix = "https://botica.example/";

        ConsultationUrlRule.IsValid(prefix + new string('a', length - prefix.Length), false).Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://botica.example")]
    public void Validate_UpdateWithoutAnHttpsAddress_IsRejected(string? url) =>
        new UpdateConsultationUrlCommandValidator(TestData.UrlPolicy()).Validate(new UpdateConsultationUrlCommand(url))
            .Errors.Select(e => e.ErrorCode).Should().Equal("Tenant.ConsultationUrl.Invalid");

    [Theory]
    [InlineData(null, false, true)]
    [InlineData("https://botica.example", false, true)]
    [InlineData("http://botica.example", false, false)]
    [InlineData("http://botica.example", true, true)]
    [InlineData("", true, false)]
    public void Validate_RegistrationAddress_IsOptionalAndFollowsTheEnvironment(string? url, bool allowHttp, bool expected)
    {
        var command = new RegisterTenantCommand(
            "20000000001",
            "EMPRESA",
            null,
            new AddressInput("150101", "LIMA", "LIMA", "LIMA", null, "AV. UNO 1", null),
            new SolInput("MODDATOS", "clave"),
            new CertificateInput("AAAA", "p"),
            url);

        var errors = new RegisterTenantCommandValidator(TestData.UrlPolicy(allowHttp)).Validate(command).Errors;

        errors.Any(e => e.ErrorCode == "Tenant.ConsultationUrl.Invalid").Should().Be(!expected);
    }
}
