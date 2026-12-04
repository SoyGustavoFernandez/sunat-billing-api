namespace SunatBilling.Application.Features.Tenants;

public sealed record CertificateInput(string PfxBase64, string Password)
{
    public override string ToString() => "CertificateInput { *** }";
}
