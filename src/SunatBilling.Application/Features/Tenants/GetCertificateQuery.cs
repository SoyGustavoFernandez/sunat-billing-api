namespace SunatBilling.Application.Features.Tenants;

public sealed record GetCertificateQuery : IRequest<Result<CertificateStatusDto>>;
