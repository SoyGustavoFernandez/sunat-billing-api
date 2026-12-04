namespace SunatBilling.Application.Features.Webhooks;

public sealed record WebhookListDto(IReadOnlyList<WebhookDto> Items);
