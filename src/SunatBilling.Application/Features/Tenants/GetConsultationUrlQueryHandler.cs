using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Tenants;

public sealed class GetConsultationUrlQueryHandler(IApplicationDbContext db, ITenantContext tenantContext)
    : IRequestHandler<GetConsultationUrlQuery, Result<ConsultationUrlDto>>
{
    public async Task<Result<ConsultationUrlDto>> Handle(GetConsultationUrlQuery request, CancellationToken cancellationToken)
    {
        // Tenants has no query filter, so the caller is selected explicitly
        var tenantId = tenantContext.TenantId;
        var tenant = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenantId, cancellationToken);
        return new ConsultationUrlDto(tenant.ConsultationUrl);
    }
}
