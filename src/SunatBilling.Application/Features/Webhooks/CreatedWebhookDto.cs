namespace SunatBilling.Application.Features.Webhooks;

public sealed record CreatedWebhookDto(Guid Id, string Url, IReadOnlyList<string> Events, string Secret, DateTime CreatedAt)
{
    public override string ToString() => "CreatedWebhookDto { *** }";
}
