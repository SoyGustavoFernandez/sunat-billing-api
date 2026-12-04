namespace SunatBilling.Application.Features.Webhooks;

public sealed record ListWebhooksQuery : IRequest<Result<WebhookListDto>>;
