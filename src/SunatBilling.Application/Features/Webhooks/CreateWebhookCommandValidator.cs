using FluentValidation;
using SunatBilling.Application.Common;
using SunatBilling.Application.Services;

namespace SunatBilling.Application.Features.Webhooks;

public sealed class CreateWebhookCommandValidator : AbstractValidator<CreateWebhookCommand>
{
    public CreateWebhookCommandValidator()
    {
        RuleFor(x => x.Url).NotEmpty().MaximumLength(500).WithErrorCodeForChain("Webhook.Url.NotAllowed");
        RuleFor(x => x.Events)
            .Must(e => e is { Count: > 0 } && e.All(v => v is not null && WebhookEvents.All.Contains(v)))
            .WithErrorCode("Webhook.Events.Invalid");
    }
}
