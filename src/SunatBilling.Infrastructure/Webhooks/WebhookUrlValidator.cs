using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SunatBilling.Infrastructure.Webhooks;

public sealed class WebhookUrlValidator(IOptions<WebhookOptions> options, IHostEnvironment environment) : IWebhookUrlValidator
{
    private const int MaxHostLength = 253;

    public async Task<bool> IsAllowedAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.UserInfo.Length > 0)
        {
            return false;
        }

        if (options.Value.AllowInsecureTargets && environment.IsDevelopment())
        {
            return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
        }

        if (uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 || uri.HostNameType != UriHostNameType.Dns)
        {
            return false;
        }

        try
        {
            // A host name over 253 characters can not exist and the resolver throws on it
            if (uri.IdnHost.Length > MaxHostLength)
            {
                return false;
            }

            var addresses = await Dns.GetHostAddressesAsync(uri.IdnHost, cancellationToken);
            return addresses.Length > 0 && Array.TrueForAll(addresses, PublicAddress.IsPublic);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            return false;
        }
    }
}
