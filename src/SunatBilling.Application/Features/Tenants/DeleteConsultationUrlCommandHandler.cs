using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Tenants;

public sealed class DeleteConsultationUrlCommandHandler(IApplicationDbContext db, ITenantContext tenantContext, TimeProvider time)
    : IRequestHandler<DeleteConsultationUrlCommand, Result>
{
    public async Task<Result> Handle(DeleteConsultationUrlCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        var tenant = await db.Tenants.SingleAsync(t => t.Id == tenantId, cancellationToken);
        tenant.ConsultationUrl = null;
        tenant.UpdatedAt = time.UtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
