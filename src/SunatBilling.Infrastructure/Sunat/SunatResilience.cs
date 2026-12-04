using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.Timeout;

namespace SunatBilling.Infrastructure.Sunat;

public static class SunatResilience
{
    public static IServiceCollection AddSunatHttpClients(this IServiceCollection services, TimeSpan timeout)
    {
        services.AddHttpClient(SunatHttpClients.Submit, c => c.Timeout = Timeout.InfiniteTimeSpan)
            .AddResilienceHandler(SunatHttpClients.Submit, pipeline => pipeline
                .AddCircuitBreaker(Breaker())
                .AddTimeout(timeout));

        services.AddHttpClient(SunatHttpClients.Query, c => c.Timeout = Timeout.InfiniteTimeSpan)
            .AddResilienceHandler(SunatHttpClients.Query, pipeline => pipeline
                .AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 2,
                    Delay = TimeSpan.FromSeconds(1),
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    ShouldHandle = args => ValueTask.FromResult(IsTransient(args.Outcome))
                })
                .AddCircuitBreaker(Breaker())
                .AddTimeout(timeout));

        return services;
    }

    private static HttpCircuitBreakerStrategyOptions Breaker() => new()
    {
        FailureRatio = 0.5,
        MinimumThroughput = 10,
        SamplingDuration = TimeSpan.FromMinutes(2),
        BreakDuration = TimeSpan.FromSeconds(30),
        ShouldHandle = args => ValueTask.FromResult(IsTransient(args.Outcome))
    };

    // HTTP 500 carries SOAP faults such as wrong credentials, so it never counts as an outage
    private static bool IsTransient(Outcome<HttpResponseMessage> outcome) =>
        outcome.Exception is HttpRequestException or TimeoutRejectedException
        || outcome.Result?.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.BadGateway
            or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
}
