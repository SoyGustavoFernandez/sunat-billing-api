using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Options;
using SunatBilling.Application.Services;

namespace SunatBilling.Infrastructure.Workers;

// Contingency queue: retries pending documents and polls tickets
public sealed partial class SubmissionWorker(
    IServiceScopeFactory scopes,
    ISubmissionQueue queue,
    IOptions<SubmissionOptions> options,
    IDatabaseErrorInspector errors,
    ILogger<SubmissionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WorkerEnabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var item = await queue.ClaimNextAsync(stoppingToken);
                if (item is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(options.Value.PollSeconds), stoppingToken);
                    continue;
                }

                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(item.TenantId);
                await scope.ServiceProvider.GetRequiredService<SubmissionProcessor>().ProcessAsync(item, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // The lease expires and the item is claimed again later
                LogFailure(logger, errors.Describe(ex));
                await Task.Delay(TimeSpan.FromSeconds(options.Value.PollSeconds), stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Submission worker cycle failed: {Failure}")]
    private static partial void LogFailure(ILogger logger, string failure);
}
