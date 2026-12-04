using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using SunatBilling.Infrastructure.Security;
using SunatBilling.WebApi.Infrastructure;

namespace SunatBilling.WebApi.Authentication;

public sealed class PlatformKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptions<AuthOptions> auth) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var value = Request.Headers[AuthSchemes.PlatformKeyHeader].ToString();
        if (value.Length == 0)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        // Comparing hashes keeps the check constant time regardless of the length
        var matches = CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(value)), SHA256.HashData(Encoding.UTF8.GetBytes(auth.Value.PlatformKey)));
        if (!matches)
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid platform key."));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AuthSchemes.PlatformClaim, "true")], Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Problems.WriteAsync(Context, StatusCodes.Status401Unauthorized, "Auth.PlatformKey.Invalid", "A valid platform key is required.");
}
