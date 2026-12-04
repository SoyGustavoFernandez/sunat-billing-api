using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Tenants;

public sealed class UpdateConsultationUrlCommandHandler(IApplicationDbContext db, ITenantContext tenantContext, TimeProvider time)
    : IRequestHandler<UpdateConsultationUrlCommand, Result<ConsultationUrlDto>>
{
    public async Task<Result<ConsultationUrlDto>> Handle(UpdateConsultationUrlCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        var tenant = await db.Tenants.SingleAsync(t => t.Id == tenantId, cancellationToken);
        tenant.ConsultationUrl = request.ConsultationUrl;
        tenant.UpdatedAt = time.UtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return new ConsultationUrlDto(tenant.ConsultationUrl);
    }
}
