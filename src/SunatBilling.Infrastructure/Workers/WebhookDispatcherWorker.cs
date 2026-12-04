using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SunatBilling.Infrastructure.Webhooks;

namespace SunatBilling.Infrastructure.Workers;

public sealed partial class WebhookDispatcherWorker(
    WebhookDispatcher dispatcher,
    IOptions<WebhookOptions> options,
    IDatabaseErrorInspector errors,
    ILogger<WebhookDispatcherWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.DispatcherEnabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await dispatcher.DispatchNextAsync(stoppingToken))
                {
                    await Task.Delay(Idle, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogFailure(logger, errors.Describe(ex));
                await Task.Delay(Idle, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Webhook dispatcher cycle failed: {Failure}")]
    private static partial void LogFailure(ILogger logger, string failure);
}
