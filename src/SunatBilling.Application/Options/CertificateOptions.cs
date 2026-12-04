namespace SunatBilling.Application.Options;

public sealed class CertificateOptions
{
    public const string Section = "Certificate";

    // The certificate subject must carry the RUC of the tenant
    public bool RequireRucMatch { get; set; } = true;
}
