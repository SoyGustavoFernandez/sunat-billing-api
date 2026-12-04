namespace SunatBilling.Domain.Enums;

// Life cycle of a RA or RC batch
public enum VoidBatchStatus
{
    Pending,
    Sending,
    AwaitingTicket,
    Accepted,
    Rejected,
    Error,
    NeedsReview
}
