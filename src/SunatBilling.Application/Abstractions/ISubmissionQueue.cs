namespace SunatBilling.Application.Abstractions;

public interface ISubmissionQueue
{
    // Cross tenant atomic claim, safe with several instances
    Task<WorkItem?> ClaimNextAsync(CancellationToken cancellationToken);
}
