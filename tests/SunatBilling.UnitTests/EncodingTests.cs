using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Moq;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Options;
using SunatBilling.Domain.Documents;
using SunatBilling.Infrastructure.Pdf;
using SunatBilling.Infrastructure.Sunat;
using SunatBilling.Infrastructure.Xml;
using UglyToad.PdfPig;

namespace SunatBilling.UnitTests;

public class EncodingTests
{
    // Accents, eñe, degree, typographic quotes and dash, then symbols outside Latin-1
    private const string Hard = "Devolución añejo 5° “doble” ‘simple’ – € Π Ω ≤";

    private static readonly UTF8Encoding Strict = new(false, true);

    private static DocumentContent Content(string description)
    {
        var content = TestData.Content();
        return content with { Lines = [content.Lines[0] with { Description = description }] };
    }

    private static byte[] Sign(DocumentContent content)
    {
        using var certificate = TestData.Certificate();
        return new XmlSigner(Options.Create(new SignatureOptions())).Sign(new UblGenerator().Generate(content, TestData.Issuer), certificate).Content;
    }

    private static string PdfWords(DocumentContent content)
    {
        var pdf = new PdfRenderer(Options.Create(new PdfOptions()))
            .Render(new PrintableDocument(content, TestData.Issuer, "D=", "q"), PdfFormat.A4);
        using var document = PdfDocument.Open(pdf);
        return string.Join(' ', document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    [Fact]
    public void Sign_HardCharacters_WritesStrictUtf8WithoutBomAndSaysSo()
    {
        var xml = Sign(Content(Hard + " \U0001F48A"));

        xml[0].Should().Be((byte)'<');
        var text = Strict.GetString(xml);
        text.Should().StartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>").And.Contain(Hard).And.Contain("\U0001F48A");
    }

    [Fact]
    public void Pack_SignedXml_KeepsEveryByteAndTheEntryName()
    {
        var xml = Sign(Content(Hard));

        var zip = new ZipPackager().Pack("20000000001-01-F001-1.xml", xml);

        new ZipPackager().UnpackSingleXml(zip).Should().Equal(xml);
        using var archive = new ZipArchive(new MemoryStream(zip));
        archive.Entries.Should().ContainSingle().Which.FullName.Should().Be("20000000001-01-F001-1.xml");
    }

    [Fact]
    public void Render_HardCharacters_PrintsThemAsWritten()
    {
        var words = PdfWords(Content(Hard));

        words.Should().Contain(Hard);
    }

    [Fact]
    public void Render_CharactersTheFontCanNotDraw_PrintsNoEmptyBoxes()
    {
        var odd = string.Concat("A", "\U0001F48A", "B", (char)0x6F22, "C", (char)0x2028, "D o", (char)0x0301, " E", (char)0x200B, "F");

        var words = PdfWords(Content(odd));

        words.Should().Contain("A?B?C").And.Contain("D ó EF").And.NotContain("\0");
    }

    [Theory]
    [InlineData(0xFFFD)]
    [InlineData(0x0085)]
    [InlineData(0x0092)]
    public void IsSafe_CharactersLeftByABrokenDecoding_AreRefused(int codePoint) =>
        XmlText.IsSafe("a" + (char)codePoint).Should().BeFalse();

    [Fact]
    public void IsSafe_HardCharacters_AreAccepted() => XmlText.IsSafe(Hard + " \U0001F48A \r\n\t").Should().BeTrue();

    [Theory]
    [InlineData("utf-8")]
    [InlineData(null)]
    public void Parse_CdrInUtf8_KeepsTheAccents(string? declared)
    {
        var header = declared is null ? string.Empty : $"<?xml version=\"1.0\" encoding=\"{declared}\"?>";
        var xml = $"{header}<ar:ApplicationResponse xmlns:ar=\"urn:oasis:names:specification:ubl:schema:xsd:ApplicationResponse-2\""
            + " xmlns:cac=\"urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2\""
            + " xmlns:cbc=\"urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2\">"
            + $"<cac:DocumentResponse><cac:Response><cbc:ResponseCode>0</cbc:ResponseCode><cbc:Description>{Hard}</cbc:Description>"
            + "</cac:Response></cac:DocumentResponse></ar:ApplicationResponse>";
        var zip = new ZipPackager().Pack("R-x.xml", Strict.GetBytes(xml));

        new CdrParser(new ZipPackager()).Parse(zip).Description.Should().Be(Hard);
    }

    [Fact]
    public async Task SendBillAsync_Request_IsUtf8WithoutBom()
    {
        var handler = new RecordingHandler([], "text/xml; charset=utf-8");

        await Client(handler).SendBillAsync(new SolCredentials("20000000001MODDATOS", "contraseña€"), "a.zip", [1], CancellationToken.None);

        handler.Sent![0].Should().Be((byte)'<');
        Strict.GetString(handler.Sent).Should().Contain("contraseña€");
        handler.SentType.Should().Be("text/xml; charset=utf-8");
    }

    [Theory]
    [InlineData("text/xml; charset=utf-8", "utf-8")]
    [InlineData("text/xml", "utf-8")]
    [InlineData("text/xml; charset=ISO-8859-1", "iso-8859-1")]
    [InlineData("text/xml; charset=utf-8", "iso-8859-1")]
    public async Task SendBillAsync_FaultText_KeepsTheAccentsWhateverTheBytes(string contentType, string bytes)
    {
        const string Fault = "<e:Envelope xmlns:e=\"http://schemas.xmlsoap.org/soap/envelope/\"><e:Body><e:Fault>"
            + "<faultcode>e:Client.0102</faultcode><faultstring>Contraseña inválida</faultstring></e:Fault></e:Body></e:Envelope>";
        var handler = new RecordingHandler(Encoding.GetEncoding(bytes).GetBytes(Fault), contentType);

        var reply = await Client(handler).SendBillAsync(new SolCredentials("20000000001MODDATOS", "x"), "a.zip", [1], CancellationToken.None);

        reply.Code.Should().Be("0102");
        reply.Message.Should().Be("Contraseña inválida");
    }

    private static SunatSoapClient Client(HttpMessageHandler handler)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        return new SunatSoapClient(factory.Object, Options.Create(new SunatOptions()));
    }

    private sealed class RecordingHandler(byte[] answer, string contentType) : HttpMessageHandler
    {
        public byte[]? Sent { get; private set; }

        public string? SentType { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            SentType = request.Content.Headers.ContentType!.ToString();
            var content = new ByteArrayContent(answer);
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);
            return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = content };
        }
    }
}
