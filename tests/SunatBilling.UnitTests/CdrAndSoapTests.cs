using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Moq;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Options;
using SunatBilling.Infrastructure.Sunat;
using SunatBilling.Infrastructure.Xml;

namespace SunatBilling.UnitTests;

public class CdrAndSoapTests
{
    private static readonly SolCredentials Credentials = new("20000000001MODDATOS", "test-<&>\"pwd");
    private readonly CdrParser _parser = new(new ZipPackager());

    private static string Cdr(string code, string notes = "", string prefix = "") => $"""
        {prefix}<ar:ApplicationResponse xmlns:ar="urn:oasis:names:specification:ubl:schema:xsd:ApplicationResponse-2"
          xmlns:cac="urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2"
          xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2">{notes}
          <cac:DocumentResponse><cac:Response><cbc:ReferenceID>F001-1</cbc:ReferenceID><cbc:ResponseCode>{code}</cbc:ResponseCode>
          <cbc:Description>texto</cbc:Description></cac:Response></cac:DocumentResponse></ar:ApplicationResponse>
        """;

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (var (name, content) in entries)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        return stream.ToArray();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("2335")]
    public void Parse_AcceptedOrRejectedCdr_ReadsTheCode(string code)
    {
        var result = _parser.Parse(Zip(("dummy/", ""), ("R-x.xml", Cdr(code))));

        result.ResponseCode.Should().Be(code);
        result.ReferenceId.Should().Be("F001-1");
        result.Notes.Should().BeEmpty();
    }

    [Fact]
    public void Parse_CdrWithObservations_ReturnsEveryNote()
    {
        var result = _parser.Parse(Zip(("R-x.xml", Cdr("0", "<cbc:Note>4252 - uno</cbc:Note><cbc:Note>4332 - dos</cbc:Note>"))));

        result.Notes.Should().Equal("4252 - uno", "4332 - dos");
    }

    [Fact]
    public void Parse_CorruptResponses_ThrowOnlyTheHandledExceptions()
    {
        var good = Zip(("R-x.xml", Cdr("0")));
        byte[][] corrupt =
        [
            [], [1, 2, 3], Encoding.UTF8.GetBytes("<html>error</html>"), good[..(good.Length / 2)],
            Zip(), Zip(("a.txt", "x")), Zip(("a.xml", Cdr("0")), ("b.xml", Cdr("0"))), Zip(("a.xml", "<broken")),
            Zip(("a.xml", "<root/>")), Zip(("a.xml", Cdr("0", prefix: "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]>"))),
            Zip(("a.xml", new string(' ', 6 * 1024 * 1024)))
        ];

        foreach (var response in corrupt)
        {
            var parse = () => _parser.Parse(response);

            parse.Should().Throw<Exception>().Which.Should().Match<Exception>(e => e is InvalidDataException || e is System.Xml.XmlException);
        }
    }

    [Theory]
    [InlineData("soap-env:Client.2335", "alterado", "2335")]
    [InlineData("soap-env:Server", "0100", "0100")]
    [InlineData("soap-env:Server", "1033 - El comprobante fue registrado previamente", "1033")]
    public async Task SendBillAsync_FaultCarryingACode_ReturnsIt(string faultCode, string faultString, string expected)
    {
        var reply = await Send(HttpStatusCode.InternalServerError, Fault(faultCode, faultString));

        reply.Kind.Should().Be(SunatReplyKind.Fault);
        reply.Code.Should().Be(expected);
    }

    [Theory]
    [InlineData("Gateway timeout after 3000 ms")]
    [InlineData("Internal error, ticket log 2026")]
    [InlineData("Servidor ocupado, intente a las 2000 horas")]
    public async Task SendBillAsync_FaultWithAnIncidentalNumber_IsNotTakenAsARejection(string faultString)
    {
        var reply = await Send(HttpStatusCode.InternalServerError, Fault("soap-env:Server", faultString));

        reply.Kind.Should().Be(SunatReplyKind.Unreachable);
        reply.MayHaveReachedSunat.Should().BeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.OK, "<ok/>")]
    [InlineData(HttpStatusCode.OK, "<r><applicationResponse>%%%not-base64</applicationResponse></r>")]
    [InlineData(HttpStatusCode.Unauthorized, "<html>")]
    public async Task SendBillAsync_UnusableAnswer_IsUnreachableWithUnknownOutcome(HttpStatusCode status, string body)
    {
        var reply = await Send(status, body);

        reply.Kind.Should().Be(SunatReplyKind.Unreachable);
        reply.MayHaveReachedSunat.Should().BeTrue();
    }

    [Fact]
    public async Task SendBillAsync_CredentialsWithXmlCharacters_AreEscapedInTheEnvelope()
    {
        string? sent = null;
        await Send(HttpStatusCode.OK, "<r/>", body => sent = body);

        System.Xml.Linq.XDocument.Parse(sent!).Descendants().Single(e => e.Name.LocalName == "Password").Value
            .Should().Be(Credentials.Password);
        Credentials.ToString().Should().NotContain(Credentials.Password);
    }

    private static string Fault(string code, string text) => $"""
        <e:Envelope xmlns:e="http://schemas.xmlsoap.org/soap/envelope/"><e:Body><e:Fault>
        <faultcode>{code}</faultcode><faultstring>{text}</faultstring></e:Fault></e:Body></e:Envelope>
        """;

    private static Task<SunatReply> Send(HttpStatusCode status, string body, Action<string>? capture = null)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(new Stub(status, body, capture)));
        var client = new SunatSoapClient(factory.Object, Options.Create(new SunatOptions()));
        return client.SendBillAsync(Credentials, "a.zip", [1], CancellationToken.None);
    }

    private sealed class Stub(HttpStatusCode status, string body, Action<string>? capture) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            capture?.Invoke(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }
}
