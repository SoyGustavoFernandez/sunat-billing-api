using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using SunatBilling.Application.Services;
using SunatBilling.Infrastructure.Security;

namespace SunatBilling.UnitTests;

public class AuditRegressionTests
{
    private const string Ruc = "20601234565";

    private static X500DistinguishedName Subject(string oid, string value)
    {
        var builder = new X500DistinguishedNameBuilder();
        builder.AddCommonName("PRUEBA 20999999999");
        builder.Add(oid, value);
        return builder.Build();
    }

    [Theory]
    [InlineData("2.5.4.11", Ruc)]
    [InlineData("2.5.4.11", "RUC " + Ruc)]
    [InlineData("2.5.4.11", "RUC:" + Ruc)]
    [InlineData("2.5.4.5", "RUC-" + Ruc)]
    [InlineData("2.5.4.5", "PNRUC " + Ruc)]
    [InlineData("2.5.4.97", "VATPE-" + Ruc)]
    [InlineData("2.5.4.97", "NTRPE-" + Ruc)]
    public void CertificateSubject_RucInASupportedAttribute_IsRead(string oid, string value) =>
        CertificateSubject.Rucs(Subject(oid, value)).Should().Equal(Ruc);

    [Theory]
    [InlineData("2.5.4.10", Ruc)]
    [InlineData("2.5.4.11", "1" + Ruc)]
    [InlineData("2.5.4.11", "SUCURSAL " + Ruc)]
    [InlineData("2.5.4.5", "DNI 12345678")]
    public void CertificateSubject_RucElsewhereOrInsideAnotherNumber_IsIgnored(string oid, string value) =>
        CertificateSubject.Rucs(Subject(oid, value)).Should().BeEmpty();

    [Fact]
    public void LogMessages_OfApplicationAndInfrastructure_NeverTakeAnException()
    {
        var offenders = new[] { typeof(DocumentIssuer).Assembly, typeof(CertificateSubject).Assembly }
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(m => m.GetCustomAttribute<LoggerMessageAttribute>() is not null)
            .Where(m => m.GetParameters().Any(p => typeof(Exception).IsAssignableFrom(p.ParameterType)))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");

        offenders.Should().BeEmpty("exception messages may carry stored values");
    }
}
