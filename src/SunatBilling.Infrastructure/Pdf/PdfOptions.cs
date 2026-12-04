namespace SunatBilling.Infrastructure.Pdf;

public sealed class PdfOptions
{
    public const string Section = "Pdf";

    // Optional TrueType overrides, otherwise well known system fonts are used
    public string? RegularFontPath { get; set; }
    public string? BoldFontPath { get; set; }

    // Page where the buyer can look the document up, printed only when the issuer has one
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

    public bool IsValid() => IsUrl(ConsultationUrl) && Tenants.Values.All(t => IsUrl(t.ConsultationUrl));

    private static bool IsUrl(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || (value.Length <= 200 && Uri.TryCreate(value.Trim(), UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp));
}
