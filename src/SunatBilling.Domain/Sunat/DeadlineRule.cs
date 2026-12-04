namespace SunatBilling.Domain.Sunat;

// Calendar day limits that apply to documents issued from EffectiveFrom on
public sealed class DeadlineRule
{
    public DateOnly EffectiveFrom { get; set; }
    public int InvoiceSubmissionDays { get; set; } = 3;
    public int ReceiptSubmissionDays { get; set; } = 7;
    public int VoidDays { get; set; } = 7;

    // True: void days count from the issue date, false: from the day the CDR was accepted
    public bool VoidCountsFromIssueDate { get; set; }
}
