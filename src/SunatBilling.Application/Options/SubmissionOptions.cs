using SunatBilling.Domain.Sunat;

namespace SunatBilling.Application.Options;

public sealed class SubmissionOptions
{
    public const string Section = "Submission";

    public int PollSeconds { get; set; } = 5;
    public int LeaseSeconds { get; set; } = 120;
    public bool WorkerEnabled { get; set; } = true;

    // Empty means the built in rules, configure to change them without redeploying
    public List<DeadlineRule> DeadlineRules { get; set; } = [];

    public DeadlinePolicy Deadlines => new(DeadlineRules.Count == 0 ? DeadlinePolicy.Defaults : DeadlineRules);
}
