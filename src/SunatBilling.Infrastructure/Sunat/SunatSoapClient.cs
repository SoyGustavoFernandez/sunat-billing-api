using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Polly.Timeout;
using SunatBilling.Application.Options;
using SunatBilling.Infrastructure.Xml;

namespace SunatBilling.Infrastructure.Sunat;

public sealed partial class SunatSoapClient(IHttpClientFactory clients, IOptions<SunatOptions> options) : ISunatSoapClient
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Service = "http://service.sunat.gob.pe";
    private static readonly XNamespace Wsse = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";

    public bool CanQueryCdr => !string.IsNullOrWhiteSpace(options.Value.CdrQueryUrl);

    public Task<SunatReply> SendBillAsync(SolCredentials credentials, string zipName, byte[] zip, CancellationToken cancellationToken) =>
        CallAsync(
            SunatHttpClients.Submit, options.Value.BillServiceUrl, credentials, "sendBill", FileParameters(zipName, zip),
            response => Value(response, "applicationResponse") is { Length: > 0 } cdr
                ? SunatReply.Cdr(Convert.FromBase64String(cdr))
                : SunatReply.Unreachable("sendBill answered without a CDR.", 200),
            cancellationToken);

    public Task<SunatReply> SendSummaryAsync(SolCredentials credentials, string zipName, byte[] zip, CancellationToken cancellationToken) =>
        CallAsync(
            SunatHttpClients.Submit, options.Value.BillServiceUrl, credentials, "sendSummary", FileParameters(zipName, zip),
            response => Value(response, "ticket") is { Length: > 0 } ticket
                ? SunatReply.TicketIssued(ticket)
                : SunatReply.Unreachable("sendSummary answered without a ticket.", 200),
            cancellationToken);

    public Task<SunatReply> GetStatusAsync(SolCredentials credentials, string ticket, CancellationToken cancellationToken) =>
        CallAsync(
            SunatHttpClients.Query, options.Value.BillServiceUrl, credentials, "getStatus", [new XElement("ticket", ticket)],
            ParseStatus,
            cancellationToken);

    public Task<SunatReply> GetStatusCdrAsync(
        SolCredentials credentials, string ruc, string documentType, string series, int number, CancellationToken cancellationToken) =>
        CallAsync(
            SunatHttpClients.Query,
            options.Value.CdrQueryUrl ?? throw new InvalidOperationException("The CDR query service is not configured."),
            credentials,
            "getStatusCdr",
            [
                new XElement("rucComprobante", ruc),
                new XElement("tipoComprobante", documentType),
                new XElement("serieComprobante", series),
                new XElement("numeroComprobante", number.ToString(CultureInfo.InvariantCulture))
            ],
            response => Value(response, "content") is { Length: > 0 } content
                ? SunatReply.Cdr(Convert.FromBase64String(content))
                : SunatReply.Fault(Value(response, "statusCode") ?? string.Empty, Value(response, "statusMessage") ?? string.Empty, 200),
            cancellationToken);

    private static SunatReply ParseStatus(XElement response)
    {
        var code = Value(response, "statusCode");
        if (code is "98" or "0098")
        {
            return SunatReply.Processing();
        }

        var content = Value(response, "content");
        if (!string.IsNullOrWhiteSpace(content) && code is "0" or "99" or "0099")
        {
            return SunatReply.Cdr(Convert.FromBase64String(content), code);
        }

        return code is null
            ? SunatReply.Unreachable("getStatus answered without a status.", 200)
            : SunatReply.Fault(code, "getStatus returned no CDR.", 200);
    }

    private static XElement[] FileParameters(string zipName, byte[] zip) =>
        [new XElement("fileName", zipName), new XElement("contentFile", Convert.ToBase64String(zip))];

    private static string? Value(XElement element, string localName) =>
        element.Descendants().FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim();

    private static string Envelope(SolCredentials credentials, string operation, XElement[] parameters) =>
        new XElement(
            Soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soapenv", Soap),
            new XAttribute(XNamespace.Xmlns + "ser", Service),
            new XAttribute(XNamespace.Xmlns + "wsse", Wsse),
            new XElement(
                Soap + "Header",
                new XElement(
                    Wsse + "Security",
                    new XElement(
                        Wsse + "UsernameToken",
                        new XElement(Wsse + "Username", credentials.Username),
                        new XElement(Wsse + "Password", credentials.Password)))),
            new XElement(Soap + "Body", new XElement(Service + operation, parameters.Cast<object>().ToArray())))
        .ToString(SaveOptions.DisableFormatting);

    private async Task<SunatReply> CallAsync(
        string clientName,
        string url,
        SolCredentials credentials,
        string operation,
        XElement[] parameters,
        Func<XElement, SunatReply> parse,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new ByteArrayContent(StrictUtf8.Instance.GetBytes(Envelope(credentials, operation, parameters)))
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("text/xml") { CharSet = "utf-8" };
            request.Headers.Add("SOAPAction", $"\"urn:{operation}\"");

            using var client = clients.CreateClient(clientName);
            using var response = await client.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;
            var charset = response.Content.Headers.ContentType?.CharSet;
            var body = TryParse(await response.Content.ReadAsByteArrayAsync(cancellationToken), charset);

            var fault = body?.Descendants(Soap + "Fault").FirstOrDefault();
            if (fault is not null)
            {
                return Fault(fault, status);
            }

            return response.IsSuccessStatusCode && body is not null
                ? parse(body)
                : SunatReply.Unreachable($"SUNAT answered HTTP {status} without a readable body.", status);
        }
        catch (BrokenCircuitException)
        {
            return SunatReply.Unreachable("The SUNAT circuit is open.", mayHaveReachedSunat: false);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError)
        {
            return SunatReply.Unreachable($"Could not connect to SUNAT: {ex.HttpRequestError}.", mayHaveReachedSunat: false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutRejectedException or OperationCanceledException or IOException or FormatException)
        {
            return SunatReply.Unreachable($"No usable answer from SUNAT: {ex.GetType().Name}.");
        }
    }

    // Bytes that are not the UTF-8 they claim to be are read as Latin-1, so no accent becomes a replacement character
    private static XElement? TryParse(byte[] body, string? charset)
    {
        var latin1 = string.Equals(charset?.Trim('"'), "iso-8859-1", StringComparison.OrdinalIgnoreCase);
        var parsed = latin1 ? null : Parse(settings => XmlReader.Create(new MemoryStream(body), settings));
        return parsed ?? Parse(settings => XmlReader.Create(new StringReader(Encoding.Latin1.GetString(body)), settings));
    }

    private static XElement? Parse(Func<XmlReaderSettings, XmlReader> open)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = open(settings);
            return XDocument.Load(reader).Root;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    // The code comes as a faultcode suffix or leads the faultstring, any other number in the text is ignored
    private static SunatReply Fault(XElement fault, int status)
    {
        var faultCode = Value(fault, "faultcode") ?? string.Empty;
        var text = Value(fault, "faultstring") ?? string.Empty;
        var detail = Value(fault, "message");
        var match = TrailingCode().Match(faultCode);
        if (!match.Success)
        {
            match = AnyCode().Match(text);
        }

        var message = string.IsNullOrWhiteSpace(detail) ? text : $"{text} {detail}".Trim();
        return match.Success
            ? SunatReply.Fault(match.Groups[1].Value, message, status)
            : SunatReply.Unreachable($"SOAP fault without a SUNAT code: {message}", status);
    }

    [GeneratedRegex(@"\.(\d{3,4})$", RegexOptions.None, 1000)]
    private static partial Regex TrailingCode();

    [GeneratedRegex(@"^\s*(\d{4})(?=\s*(?:$|[-:]))", RegexOptions.None, 1000)]
    private static partial Regex AnyCode();
}
