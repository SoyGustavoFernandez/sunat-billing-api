using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using SunatBilling.Infrastructure.Security;

namespace SunatBilling.UnitTests;

public class CertificateLoaderTests
{
    private const string Password = "p";

    private static byte[] Pfx(int fromDays = -1, int toDays = 30, X509KeyUsageFlags? usage = null, bool withKey = true)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=TEST", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (usage is { } flags)
        {
            request.CertificateExtensions.Add(new X509KeyUsageExtension(flags, critical: true));
        }

        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(fromDays), DateTimeOffset.UtcNow.AddDays(toDays));
        if (withKey)
        {
            return certificate.Export(X509ContentType.Pfx, Password);
        }

        using var publicOnly = X509CertificateLoader.LoadCertificate(certificate.RawData);
        return publicOnly.Export(X509ContentType.Pfx, Password);
    }

    private static CertificateLoader Loader(int daysFromNow = 0) => new(new ShiftedTime(TimeSpan.FromDays(daysFromNow)));

    [Theory]
    [InlineData(null)]
    [InlineData(X509KeyUsageFlags.DigitalSignature)]
    [InlineData(X509KeyUsageFlags.NonRepudiation)]
    public void Inspect_KeyThatMaySign_ReturnsItsValidity(X509KeyUsageFlags? usage)
    {
        var result = Loader().Inspect(Pfx(usage: usage), Password);

        result.IsSuccess.Should().BeTrue();
        result.Value.NotAfter.Should().BeCloseTo(DateTime.UtcNow.AddDays(30), TimeSpan.FromMinutes(1));
        result.Value.NotAfter.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Inspect_KeyNotAllowedToSign_IsRejected() =>
        Loader().Inspect(Pfx(usage: X509KeyUsageFlags.KeyEncipherment), Password).Error.Code.Should().Be("Tenant.Certificate.Invalid");

    [Fact]
    public void Inspect_FileWithoutPrivateKey_IsRejected() =>
        Loader().Inspect(Pfx(withKey: false), Password).Error.Code.Should().Be("Tenant.Certificate.Invalid");

    [Theory]
    [InlineData(1, 30)]
    [InlineData(-30, -1)]
    public void Inspect_OutOfValidity_IsRejected(int fromDays, int toDays) =>
        Loader().Inspect(Pfx(fromDays, toDays), Password).Error.Code.Should().Be("Tenant.Certificate.Expired");

    [Theory]
    [InlineData(-2, false)]
    [InlineData(0, true)]
    [InlineData(31, false)]
    public void CheckUsable_AtSigningTime_FollowsTheClock(int daysFromNow, bool expected)
    {
        using var certificate = Loader().Load(Pfx(), Password);

        Loader(daysFromNow).CheckUsable(certificate).IsSuccess.Should().Be(expected);
    }

    private sealed class ShiftedTime(TimeSpan shift) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + shift;
    }
}
