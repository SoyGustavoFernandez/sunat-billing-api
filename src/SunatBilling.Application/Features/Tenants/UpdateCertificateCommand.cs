namespace SunatBilling.Application.Features.Tenants;

public sealed record UpdateCertificateCommand(string PfxBase64, string Password) : IRequest<Result<CertificateResponse>>
{
    public override string ToString() => "UpdateCertificateCommand { *** }";
}
