namespace SunatBilling.Infrastructure.Webhooks;

public sealed class WebhookOptions
{
    public const string Section = "Webhooks";

    // Only honored in Development, for local receivers
    public bool AllowInsecureTargets { get; set; }
    public bool DispatcherEnabled { get; set; } = true;
}
