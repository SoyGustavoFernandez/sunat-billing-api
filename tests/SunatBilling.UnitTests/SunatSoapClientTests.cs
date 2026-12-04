using System.Net;
using Microsoft.Extensions.Options;
using Moq;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Options;
using SunatBilling.Infrastructure.Sunat;

namespace SunatBilling.UnitTests;

public class SunatSoapClientTests
{
    private static readonly SolCredentials Credentials = new("20000000001MODDATOS", "test");

    [Fact]
    public async Task SendBillAsync_SoapFault_ReturnsTheSunatCode()
    {
        const string Fault = """
            <soap-env:Envelope xmlns:soap-env="http://schemas.xmlsoap.org/soap/envelope/"><soap-env:Body><soap-env:Fault>
            <faultcode>soap-env:Client.0102</faultcode><faultstring>Usuario o contraseña incorrectos</faultstring>
            </soap-env:Fault></soap-env:Body></soap-env:Envelope>
            """;
        var client = Client(HttpStatusCode.InternalServerError, Fault);

        var reply = await client.SendBillAsync(Credentials, "a.zip", [1], CancellationToken.None);

        reply.Kind.Should().Be(SunatReplyKind.Fault);
        reply.Code.Should().Be("0102");
    }

    [Fact]
    public async Task SendSummaryAsync_UnreadableServerError_ReturnsUnreachable()
    {
        var client = Client(HttpStatusCode.BadGateway, "<html>bad gateway");

        var reply = await client.SendSummaryAsync(Credentials, "a.zip", [1], CancellationToken.None);

        reply.Kind.Should().Be(SunatReplyKind.Unreachable);
        reply.MayHaveReachedSunat.Should().BeTrue();
    }

    private static SunatSoapClient Client(HttpStatusCode status, string body)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(new StubHandler(status, body)));
        return new SunatSoapClient(factory.Object, Options.Create(new SunatOptions()));
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}
