using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Tenants;

public sealed class GetCertificateQueryHandler(IApplicationDbContext db, TimeProvider time)
    : IRequestHandler<GetCertificateQuery, Result<CertificateStatusDto>>
{
    public async Task<Result<CertificateStatusDto>> Handle(GetCertificateQuery request, CancellationToken cancellationToken)
    {
        // The tenant query filter limits this to the caller
        var certificate = await db.TenantCertificates.AsNoTracking().SingleOrDefaultAsync(c => c.IsActive, cancellationToken);
        if (certificate is null)
        {
            return Error.NotFound("Tenant.Certificate.NotFound", "There is no active certificate.");
        }

        var now = time.UtcNow();
        var notBefore = DateTime.SpecifyKind(certificate.NotBefore, DateTimeKind.Utc);
        var notAfter = DateTime.SpecifyKind(certificate.NotAfter, DateTimeKind.Utc);
        return new CertificateStatusDto(
            certificate.Thumbprint,
            certificate.Subject,
            notBefore,
            notAfter,
            (int)Math.Floor((notAfter - now).TotalDays),
            notBefore <= now && notAfter > now);
    }
}
