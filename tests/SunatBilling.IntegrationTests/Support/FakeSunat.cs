using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace SunatBilling.IntegrationTests.Support;

public sealed record SunatCall(string Operation, string Ruc, string Password, string? FileName, byte[]? Zip, string? Ticket);

// Stands in for billService behind the real SOAP client, scripted per issuer RUC
public sealed class FakeSunat : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, Func<SunatCall, Task<HttpResponseMessage>>> _scripts = new();

    public ConcurrentQueue<SunatCall> Calls { get; } = new();

    public IReadOnlyList<SunatCall> CallsOf(string ruc, string? operation = null) =>
        Calls.Where(c => c.Ruc == ruc && (operation is null || c.Operation == operation)).ToList();

    public void Script(string ruc, Func<SunatCall, HttpResponseMessage> answer) => _scripts[ruc] = call => Task.FromResult(answer(call));

    public void ScriptAsync(string ruc, Func<SunatCall, Task<HttpResponseMessage>> answer) => _scripts[ruc] = answer;

    public void Reset(string ruc) => _scripts.TryRemove(ruc, out _);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var envelope = XDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        string? Value(string name)
        {
            return envelope.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value;
        }

        var operation = envelope.Descendants().First(e => e.Name.LocalName == "Body").Elements().First().Name.LocalName;
        var file = Value("contentFile");
        var call = new SunatCall(
            operation, Value("Username")![..11], Value("Password")!, Value("fileName"), file is null ? null : Convert.FromBase64String(file), Value("ticket"));
        Calls.Enqueue(call);

        var answer = _scripts.TryGetValue(call.Ruc, out var script) ? script(call) : Task.FromResult(Default(call));
        return await answer.WaitAsync(cancellationToken);
    }

    public static HttpResponseMessage Default(SunatCall call) => call.Operation switch
    {
        "sendBill" => Bill("0"),
        "sendSummary" => Soap("<ticket>1700000000001</ticket>"),
        _ => Status("0", Cdr("0"))
    };

    public static HttpResponseMessage Bill(string code, params string[] notes) =>
        Soap($"<applicationResponse>{Convert.ToBase64String(Cdr(code, notes))}</applicationResponse>");

    public static HttpResponseMessage Status(string statusCode, byte[]? cdr) => Soap(
        $"<status>{(cdr is null ? string.Empty : $"<content>{Convert.ToBase64String(cdr)}</content>")}<statusCode>{statusCode}</statusCode></status>");

    public static HttpResponseMessage Fault(string code, string message = "fault") => new(HttpStatusCode.InternalServerError)
    {
        Content = new StringContent(
            $"""<e:Envelope xmlns:e="http://schemas.xmlsoap.org/soap/envelope/"><e:Body><e:Fault><faultcode>e:Client.{code}</faultcode><faultstring>{message}</faultstring></e:Fault></e:Body></e:Envelope>""")
    };

    public static HttpResponseMessage Soap(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($"""<e:Envelope xmlns:e="http://schemas.xmlsoap.org/soap/envelope/"><e:Body><r>{body}</r></e:Body></e:Envelope>""")
    };

    public static byte[] Cdr(string code, params string[] notes)
    {
        var xml = $"""
            <ar:ApplicationResponse xmlns:ar="urn:oasis:names:specification:ubl:schema:xsd:ApplicationResponse-2"
              xmlns:cac="urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2"
              xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2">{string.Concat(notes.Select(n => $"<cbc:Note>{n}</cbc:Note>"))}
              <cac:DocumentResponse><cac:Response><cbc:ResponseCode>{code}</cbc:ResponseCode><cbc:Description>respuesta {code}</cbc:Description>
              </cac:Response></cac:DocumentResponse></ar:ApplicationResponse>
            """;
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            using var entry = archive.CreateEntry("R-cdr.xml").Open();
            entry.Write(Encoding.UTF8.GetBytes(xml));
        }

        return stream.ToArray();
    }
}
