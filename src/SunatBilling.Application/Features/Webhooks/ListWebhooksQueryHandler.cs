using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Webhooks;

public sealed class ListWebhooksQueryHandler(IApplicationDbContext db) : IRequestHandler<ListWebhooksQuery, Result<WebhookListDto>>
{
    public async Task<Result<WebhookListDto>> Handle(ListWebhooksQuery request, CancellationToken cancellationToken)
    {
        var endpoints = await db.WebhookEndpoints.AsNoTracking()
            .Where(e => e.IsActive).OrderBy(e => e.CreatedAt).ToListAsync(cancellationToken);
        return new WebhookListDto(endpoints.Select(e => new WebhookDto(e.Id, e.Url, e.EventsCsv.Split(','), e.CreatedAt)).ToList());
    }
}
