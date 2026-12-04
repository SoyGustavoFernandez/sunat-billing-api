namespace SunatBilling.Application.Features.Webhooks;

public sealed record CreateWebhookCommand(string Url, IReadOnlyList<string> Events) : IRequest<Result<CreatedWebhookDto>>;
