using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Tenants;

public sealed class RotateApiKeyCommandHandler(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    IApiKeyFactory apiKeys,
    TimeProvider time) : IRequestHandler<RotateApiKeyCommand, Result<RotateApiKeyResponse>>
{
    private static readonly TimeSpan Overlap = TimeSpan.FromHours(24);

    public async Task<Result<RotateApiKeyResponse>> Handle(RotateApiKeyCommand request, CancellationToken cancellationToken)
    {
        var now = time.UtcNow();
        var expiresAt = now.Add(Overlap);
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);

        // Conditional update, only one rotation per key wins even when two arrive at once
        var rotated = await db.ApiKeys
            .Where(k => k.Id == request.CurrentApiKeyId && k.ExpiresAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(k => k.ExpiresAt, expiresAt), cancellationToken);
        if (rotated == 0)
        {
            return Error.Conflict("Auth.ApiKey.AlreadyRotated", "This API key was already rotated, use the newer one.");
        }

        var created = apiKeys.Create();
        db.ApiKeys.Add(new ApiKey
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantContext.TenantId,
            Prefix = created.Prefix,
            KeyHash = created.Hash,
            CreatedAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new RotateApiKeyResponse(created.PlainText, expiresAt);
    }
}
