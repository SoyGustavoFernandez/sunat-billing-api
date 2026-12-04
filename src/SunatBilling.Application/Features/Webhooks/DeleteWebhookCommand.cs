namespace SunatBilling.Application.Features.Webhooks;

public sealed record DeleteWebhookCommand(Guid Id) : IRequest<Result>;
