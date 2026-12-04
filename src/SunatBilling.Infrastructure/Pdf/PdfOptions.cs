using SunatBilling.Application.Common;

namespace SunatBilling.Infrastructure.Pdf;

public sealed class PdfOptions
{
    public const string Section = "Pdf";

    // Optional TrueType overrides, otherwise well known system fonts are used
    public string? RegularFontPath { get; set; }
    public string? BoldFontPath { get; set; }

    // Fallback page where the buyer looks the document up, for issuers that stored none
    public string? ConsultationUrl { get; set; }

    // Per issuer overrides keyed by RUC
    public Dictionary<string, PdfTenantOptions> Tenants { get; set; } = [];

    public string? ConsultationUrlFor(string ruc)
    {
        var url = Tenants.TryGetValue(ruc, out var tenant) && !string.IsNullOrWhiteSpace(tenant.ConsultationUrl)
            ? tenant.ConsultationUrl
            : ConsultationUrl;
        return string.IsNullOrWhiteSpace(url) ? null : url.Trim();
    }

    public bool IsValid(bool allowHttp) =>
        IsUrl(ConsultationUrl, allowHttp) && Tenants.Values.All(t => IsUrl(t.ConsultationUrl, allowHttp));

    private static bool IsUrl(string? value, bool allowHttp) =>
        string.IsNullOrWhiteSpace(value) || ConsultationUrlRule.IsValid(value.Trim(), allowHttp);
}
