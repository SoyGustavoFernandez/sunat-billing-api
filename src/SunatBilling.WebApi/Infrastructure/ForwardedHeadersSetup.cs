using Microsoft.AspNetCore.HttpOverrides;

namespace SunatBilling.WebApi.Infrastructure;

public static class ForwardedHeadersSetup
{
    // Behind an unlisted proxy every client shares its address, and one attacker would block them all
    public static void AddApiForwardedHeaders(this WebApplicationBuilder builder)
    {
        var networks = (builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(System.Net.IPNetwork.Parse)
            .ToList();
        var noProxy = bool.TryParse(builder.Configuration["ForwardedHeaders:NoProxy"], out var value) && value;
        if (!builder.Environment.IsDevelopment() && networks.Count == 0 && !noProxy)
        {
            throw new InvalidOperationException(
                "Set ForwardedHeaders:KnownNetworks with the CIDR of the proxy, or ForwardedHeaders:NoProxy=true when clients connect directly.");
        }

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            // The client address is taken from the header only for the configured proxy networks
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            networks.ForEach(options.KnownIPNetworks.Add);
        });
    }
}
