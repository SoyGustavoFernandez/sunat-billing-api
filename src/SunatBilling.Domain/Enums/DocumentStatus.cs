namespace SunatBilling.Domain.Enums;

// Persisted as text, see the state machine in Document
public enum DocumentStatus
{
    Pending,
    Sending,
    Accepted,
    Rejected,
    Error,
    NeedsReview,
    Voiding,
    Voided
}
