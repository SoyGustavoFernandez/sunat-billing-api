namespace SunatBilling.Domain.Enums;

// Why an item ended in Error or NeedsReview
public enum ErrorCategory
{
    Credentials,
    Content,
    Expired,
    Internal
}
