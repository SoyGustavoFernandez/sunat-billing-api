using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Webhooks;

public sealed class DeleteWebhookCommandHandler(IApplicationDbContext db) : IRequestHandler<DeleteWebhookCommand, Result>
{
    public async Task<Result> Handle(DeleteWebhookCommand request, CancellationToken cancellationToken)
    {
        var endpoint = await db.WebhookEndpoints.SingleOrDefaultAsync(e => e.Id == request.Id && e.IsActive, cancellationToken);
        if (endpoint is null)
        {
            return Result.Failure(Error.NotFound("Webhook.NotFound", "The webhook does not exist."));
        }

        endpoint.IsActive = false;
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
