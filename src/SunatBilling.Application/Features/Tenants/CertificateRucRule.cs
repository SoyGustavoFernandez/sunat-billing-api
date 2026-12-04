using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Options;

namespace SunatBilling.Application.Features.Tenants;

internal static class CertificateRucRule
{
    public static Error? Check(CertificateInfo certificate, string ruc, CertificateOptions options) =>
        options.RequireRucMatch && !certificate.SubjectRucs.Contains(ruc)
            ? Error.Validation("Tenant.Certificate.RucMismatch", "The certificate subject does not carry the RUC of the tenant.")
            : null;
}
