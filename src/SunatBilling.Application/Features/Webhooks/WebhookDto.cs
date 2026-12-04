namespace SunatBilling.Application.Features.Webhooks;

public sealed record WebhookDto(Guid Id, string Url, IReadOnlyList<string> Events, DateTime CreatedAt);
