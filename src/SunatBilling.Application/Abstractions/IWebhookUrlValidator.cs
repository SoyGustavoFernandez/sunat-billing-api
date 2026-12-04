namespace SunatBilling.Application.Abstractions;

public interface IWebhookUrlValidator
{
    Task<bool> IsAllowedAsync(string url, CancellationToken cancellationToken);
}
