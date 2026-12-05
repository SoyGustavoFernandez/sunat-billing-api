using SunatBilling.Application.Features.Documents;
using SunatBilling.Application.Features.Tenants;
using SunatBilling.Application.Features.Voids;
using SunatBilling.Application.Features.Webhooks;

namespace SunatBilling.WebApi.Infrastructure;

// Fictitious data shown by Swagger, a test sends every request example to the API
public static class ApiExamples
{
    // Shown on the operations whose example carries the SOL placeholder
    public const string SolHint = "CLAVE_SOL_PRUEBAS is a placeholder, replace it with the SOL secret of the user. The public SUNAT Beta value is in README.md, section \"Primer uso\".";

    public static readonly IReadOnlyDictionary<Type, string> Requests = new Dictionary<Type, string>
    {
        [typeof(RegisterTenantCommand)] = /*lang=json,strict*/ """
            {"ruc":"20601234565","legalName":"BOTICA EJEMPLO S.A.C.","tradeName":"Botica Ejemplo",
             "address":{"ubigeo":"150101","department":"LIMA","province":"LIMA","district":"LIMA","addressLine":"AV. EJEMPLO 123","establishmentCode":"0000"},
             "sol":{"user":"MODDATOS","password":"CLAVE_SOL_PRUEBAS"},
             "certificate":{"pfxBase64":"BASE64_DEL_PFX","password":"CLAVE_DEL_PFX"},
             "consultationUrl":"https://botica.ejemplo.com/consulta"}
            """,
        [typeof(UpdateConsultationUrlCommand)] = /*lang=json,strict*/ """{"consultationUrl":"https://botica.ejemplo.com/consulta"}""",
        [typeof(UpdateCertificateCommand)] = /*lang=json,strict*/ """{"pfxBase64":"BASE64_DEL_PFX","password":"CLAVE_DEL_PFX"}""",
        [typeof(UpdateCredentialsCommand)] = /*lang=json,strict*/ """{"user":"MODDATOS","password":"CLAVE_SOL_PRUEBAS"}""",
        [typeof(IssueInvoiceCommand)] = /*lang=json,strict*/ """
            {"externalId":"venta-001","documentType":"01","series":"F001","issueDate":"2026-12-04","currency":"PEN","pricesIncludeIgv":true,
             "customer":{"documentType":"6","documentNumber":"20123456786","name":"CLIENTE EJEMPLO S.A."},
             "paymentTerms":{"type":"cash"},
             "branch":{"name":"Sucursal Miraflores","address":"AV. LARCO 500, MIRAFLORES","establishmentCode":"0001"},
             "lines":[{"code":"MED-001","description":"PARACETAMOL 500 MG TABLETA","unitCode":"NIU","quantity":10,"unitPrice":0.5,"taxType":"taxed"}]}
            """,
        [typeof(IssueCreditNoteCommand)] = /*lang=json,strict*/ """
            {"externalId":"devolucion-001","series":"F001","issueDate":"2026-12-04",
             "affectedDocument":{"documentType":"01","series":"F001","number":1},"reasonCode":"07","reason":"Devolucion de 2 unidades",
             "pricesIncludeIgv":true,"lines":[{"description":"PARACETAMOL 500 MG TABLETA","quantity":2,"unitPrice":0.5}]}
            """,
        [typeof(IssueDebitNoteCommand)] = /*lang=json,strict*/ """
            {"externalId":"mora-001","series":"F001","issueDate":"2026-12-04",
             "affectedDocument":{"documentType":"01","series":"F001","number":1},"reasonCode":"01","reason":"Intereses por mora",
             "pricesIncludeIgv":true,"lines":[{"description":"INTERES POR MORA","unitCode":"ZZ","quantity":1,"unitPrice":11.8}]}
            """,
        [typeof(VoidDocumentsCommand)] = /*lang=json,strict*/ """
            {"externalId":"anulacion-001","documents":[{"documentId":"0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01","reason":"ERROR EN EL RUC"}]}
            """,
        [typeof(CreateWebhookCommand)] = /*lang=json,strict*/ """{"url":"https://erp.ejemplo.com/hooks/sunat","events":["document.accepted","document.rejected"]}"""
    };

    public static readonly IReadOnlyDictionary<Type, string> Responses = new Dictionary<Type, string>
    {
        [typeof(ConsultationUrlDto)] = /*lang=json,strict*/ """{"consultationUrl":"https://botica.ejemplo.com/consulta"}""",
        [typeof(DocumentDto)] = /*lang=json,strict*/ """
            {"id":"0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01","externalId":"venta-001","documentType":"01","series":"F001","number":1,
             "fullNumber":"F001-1","issueDate":"2026-12-04","currency":"PEN","status":"Accepted",
             "totals":{"taxableAmount":4.24,"exemptAmount":0,"unaffectedAmount":0,"freeAmount":0,"igvAmount":0.76,"totalAmount":5.00}}
            """
    };

    // Codes an operation really answers, the ones not listed take the generic code of their status
    private static readonly Dictionary<string, string> Codes = new(StringComparer.Ordinal)
    {
        ["401 POST api/v1/tenants"] = "Auth.PlatformKey.Invalid",
        ["400 GET api/v1/documents/{id}/pdf"] = "Document.Pdf.Format.Invalid",
        ["404 GET api/v1/documents/{id}"] = "Document.NotFound",
        ["404 GET api/v1/documents/{id}/xml"] = "Document.NotFound",
        ["404 GET api/v1/documents/{id}/cdr"] = "Document.Cdr.NotAvailable",
        ["404 GET api/v1/documents/{id}/pdf"] = "Document.NotFound",
        ["404 GET api/v1/documents/voided/{id}"] = "Void.NotFound",
        ["404 POST api/v1/documents/voided"] = "Document.NotFound",
        ["404 GET api/v1/tenants/me/certificate"] = "Tenant.Certificate.NotFound",
        ["404 DELETE api/v1/webhooks/{id}"] = "Webhook.NotFound",
        ["409 POST api/v1/tenants"] = "Tenant.Ruc.Duplicated",
        ["409 POST api/v1/tenants/me/api-keys/rotate"] = "Auth.ApiKey.AlreadyRotated",
        ["409 POST api/v1/documents/invoices"] = "Document.ExternalId.Conflict",
        ["409 POST api/v1/documents/credit-notes"] = "Document.ExternalId.Conflict",
        ["409 POST api/v1/documents/debit-notes"] = "Document.ExternalId.Conflict",
        ["409 POST api/v1/documents/voided"] = "Void.ExternalId.Conflict",
        ["409 POST api/v1/webhooks"] = "Webhook.Limit.Exceeded",
        ["422 POST api/v1/documents/invoices"] = "Document.Series.Exhausted",
        ["422 POST api/v1/documents/credit-notes"] = "Document.Affected.NotFound",
        ["422 POST api/v1/documents/debit-notes"] = "Document.Affected.NotFound",
        ["422 POST api/v1/documents/voided"] = "Void.Document.DeadlineExceeded"
    };

    public static string Problem(string operation, int status) =>
        $$"""{"type":"about:blank","status":{{status}},"code":"{{Code(operation, status)}}","traceId":"0HN8A1B2C3D4E:00000001"}""";

    private static string Code(string operation, int status) => Codes.GetValueOrDefault($"{status} {operation}") ?? status switch
    {
        StatusCodes.Status400BadRequest => "Request.Validation",
        StatusCodes.Status401Unauthorized => "Auth.Required",
        StatusCodes.Status409Conflict => "Concurrency.Conflict",
        StatusCodes.Status413PayloadTooLarge => "Request.TooLarge",
        _ => "Request.RateLimited"
    };
}
