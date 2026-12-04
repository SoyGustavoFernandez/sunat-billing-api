namespace SunatBilling.Application.Options;

public sealed class SunatOptions
{
    public const string Section = "Sunat";

    public string BillServiceUrl { get; set; } = "https://e-beta.sunat.gob.pe/ol-ti-itcpfegem-beta/billService";
    public string? CdrQueryUrl { get; set; }
    public int TimeoutSeconds { get; set; } = 30;
    public decimal IgvRate { get; set; } = 0.18m;

    // Anything but the SUNAT production host prints documents as having no tax value
    public bool IsProductionEndpoint =>
        Uri.TryCreate(BillServiceUrl, UriKind.Absolute, out var url) && url.Host.Equals("e-factura.sunat.gob.pe", StringComparison.OrdinalIgnoreCase);
}
