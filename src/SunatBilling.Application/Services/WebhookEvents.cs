namespace SunatBilling.Application.Services;

public static class WebhookEvents
{
    public const string DocumentAccepted = "document.accepted";
    public const string DocumentRejected = "document.rejected";
    public const string DocumentError = "document.error";
    public const string DocumentNeedsReview = "document.needs_review";
    public const string DocumentVoided = "document.voided";
    public const string VoidRejected = "void.rejected";

    public static readonly IReadOnlySet<string> All = new HashSet<string>
    {
        DocumentAccepted, DocumentRejected, DocumentError, DocumentNeedsReview, DocumentVoided, VoidRejected
    };
}
