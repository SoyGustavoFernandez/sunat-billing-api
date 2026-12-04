using SunatBilling.Domain.Documents;

namespace SunatBilling.Domain.Sunat;

public sealed class DeadlinePolicy(IReadOnlyCollection<DeadlineRule> rules)
{
    // Rules in force when nothing is configured, 2027 anchors voids on the generation date
    public static readonly IReadOnlyCollection<DeadlineRule> Defaults =
    [
        new() { EffectiveFrom = new DateOnly(2000, 1, 1) },
        new() { EffectiveFrom = new DateOnly(2027, 1, 1), VoidCountsFromIssueDate = true }
    ];

    public DeadlineRule For(DateOnly issueDate) =>
        rules.Where(r => r.EffectiveFrom <= issueDate).OrderByDescending(r => r.EffectiveFrom).FirstOrDefault() ?? new DeadlineRule();

    public DateOnly LastSubmissionDay(string documentType, string? affectedType, DateOnly issueDate)
    {
        var rule = For(issueDate);
        var isReceipt = documentType == DocumentTypes.Receipt || affectedType == DocumentTypes.Receipt;
        return issueDate.AddDays(isReceipt ? rule.ReceiptSubmissionDays : rule.InvoiceSubmissionDays);
    }

    public DateOnly LastVoidDay(DateOnly issueDate, DateOnly acceptedDate)
    {
        var rule = For(issueDate);
        return (rule.VoidCountsFromIssueDate ? issueDate : acceptedDate).AddDays(rule.VoidDays);
    }
}
