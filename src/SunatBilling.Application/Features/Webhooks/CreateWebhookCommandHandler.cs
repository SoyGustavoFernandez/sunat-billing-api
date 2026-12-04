using System.Security.Cryptography;
using System.Text;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Webhooks;

public sealed class CreateWebhookCommandHandler(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    IWebhookUrlValidator urls,
    ISecretProtector protector,
    IDatabaseErrorInspector errors,
    ITransactionLock locks,
    TimeProvider time) : IRequestHandler<CreateWebhookCommand, Result<CreatedWebhookDto>>
{
    private const int MaxActive = 5;

    public async Task<Result<CreatedWebhookDto>> Handle(CreateWebhookCommand request, CancellationToken cancellationToken)
    {
        if (!await urls.IsAllowedAsync(request.Url, cancellationToken))
        {
            return Error.Validation("Webhook.Url.NotAllowed", "The URL must be a public https address on port 443.");
        }

        await using var transaction = await db.BeginTransactionAsync(cancellationToken);

        // Counting and inserting under one lock, parallel requests can not pass the limit together
        await locks.AcquireAsync(tenantContext.TenantId, "webhooks", cancellationToken);
        if (await db.WebhookEndpoints.CountAsync(e => e.IsActive, cancellationToken) >= MaxActive)
        {
            return Error.Conflict("Webhook.Limit.Exceeded", "Only five active webhooks are allowed.");
        }

        var secret = "whsec_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var secretProtected = protector.Protect(Encoding.UTF8.GetBytes(secret), tenantContext.TenantId, SecretPurpose.WebhookSecret);
        var events = request.Events.Distinct().ToList();
        var endpoint = new WebhookEndpoint
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantContext.TenantId,
            Url = request.Url,
            SecretCipher = secretProtected.Cipher,
            Nonce = secretProtected.Nonce,
            Tag = secretProtected.Tag,
            KeyId = secretProtected.KeyId,
            EventsCsv = string.Join(',', events),
            CreatedAt = time.UtcNow()
        };
        db.WebhookEndpoints.Add(endpoint);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (errors.UniqueViolation(ex) == "UX_WebhookEndpoints_Url")
        {
            return Error.Conflict("Webhook.Url.Duplicated", "The URL is already registered.");
        }

        return new CreatedWebhookDto(endpoint.Id, endpoint.Url, events, secret, endpoint.CreatedAt);
    }
}
