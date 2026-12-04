using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Services;

namespace SunatBilling.Application.Features.Tenants;

public sealed class UpdateCredentialsCommandHandler(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    TenantSecrets secrets,
    ISeriesNumberAllocator numbers,
    TimeProvider time) : IRequestHandler<UpdateCredentialsCommand, Result>
{
    public async Task<Result> Handle(UpdateCredentialsCommand request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        var current = await db.TenantCredentials.SingleAsync(cancellationToken);
        var updated = secrets.CreateCredential(tenantContext.TenantId, request.User, request.Password);
        current.SolUser = updated.SolUser;
        current.SolPasswordCipher = updated.SolPasswordCipher;
        current.Nonce = updated.Nonce;
        current.Tag = updated.Tag;
        current.KeyId = updated.KeyId;
        current.UpdatedAt = updated.UpdatedAt;

        await CredentialErrorRequeuer.RequeueAsync(db, numbers, tenantContext.TenantId, time, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }
}
