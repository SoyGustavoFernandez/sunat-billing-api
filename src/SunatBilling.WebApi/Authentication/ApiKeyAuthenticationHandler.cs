using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Infrastructure.Security;
using SunatBilling.WebApi.Infrastructure;

namespace SunatBilling.WebApi.Authentication;

public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApplicationDbContext db) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var value = Request.Headers[AuthSchemes.ApiKeyHeader].ToString();
        if (value.Length == 0)
        {
            return AuthenticateResult.NoResult();
        }

        var prefix = ApiKeyFactory.PrefixOf(value);

        // The only lookup that crosses tenants: the key is what identifies the tenant
        var key = prefix is null
            ? null
            : await db.ApiKeys.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(k => k.Prefix == prefix, Context.RequestAborted);
        if (key is null
            || !CryptographicOperations.FixedTimeEquals(key.KeyHash, ApiKeyFactory.Hash(value))
            || !await TenantAccess.TryEnterAsync(Context.RequestServices, key.TenantId, key.Id, Context.RequestAborted))
        {
            return AuthenticateResult.Fail("Invalid API key.");
        }

        var identity = new ClaimsIdentity(
            [new Claim(AuthSchemes.TenantClaim, key.TenantId.ToString()), new Claim(AuthSchemes.ApiKeyClaim, key.Id.ToString())],
            Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Problems.WriteAsync(
            Context,
            StatusCodes.Status401Unauthorized,
            Request.Headers.ContainsKey(AuthSchemes.ApiKeyHeader) ? "Auth.ApiKey.Invalid" : "Auth.Required",
            "Authentication is required.");
}
