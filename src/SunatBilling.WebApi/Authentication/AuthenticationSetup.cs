using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SunatBilling.Infrastructure.Security;
using SunatBilling.WebApi.Infrastructure;

namespace SunatBilling.WebApi.Authentication;

public static class AuthenticationSetup
{
    public static IServiceCollection AddApiAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(AuthSchemes.Tenant)
            .AddPolicyScheme(AuthSchemes.Tenant, null, o => o.ForwardDefaultSelector = context =>
                context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                    ? AuthSchemes.Bearer
                    : AuthSchemes.ApiKey)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(AuthSchemes.ApiKey, null)
            .AddScheme<AuthenticationSchemeOptions, PlatformKeyAuthenticationHandler>(AuthSchemes.PlatformKey, null)
            .AddJwtBearer(AuthSchemes.Bearer);

        services.AddOptions<JwtBearerOptions>(AuthSchemes.Bearer).Configure<IOptions<AuthOptions>>((jwt, auth) =>
        {
            jwt.MapInboundClaims = false;
            jwt.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = auth.Value.JwtIssuer,
                ValidAudience = auth.Value.JwtAudience,
                IssuerSigningKey = TokenIssuer.SigningKey(auth.Value),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30)
            };
            jwt.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    // Revoked keys and inactive tenants invalidate tokens already issued
                    var valid = Guid.TryParse(context.Principal?.FindFirst(AuthSchemes.TenantClaim)?.Value, out var tenantId)
                        && Guid.TryParse(context.Principal?.FindFirst(AuthSchemes.ApiKeyClaim)?.Value, out var keyId)
                        && await TenantAccess.TryEnterAsync(
                            context.HttpContext.RequestServices, tenantId, keyId, context.HttpContext.RequestAborted);
                    if (!valid)
                    {
                        context.Fail("The token is no longer valid.");
                    }
                },
                OnChallenge = context =>
                {
                    context.HandleResponse();
                    return Problems.WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, "Auth.Token.Invalid", "The token is not valid.");
                }
            };
        });

        var tenantPolicy = new AuthorizationPolicyBuilder(AuthSchemes.Tenant)
            .RequireAuthenticatedUser().RequireClaim(AuthSchemes.TenantClaim).Build();
        services.AddAuthorizationBuilder()
            .SetDefaultPolicy(tenantPolicy)
            .SetFallbackPolicy(tenantPolicy)
            .AddPolicy(AuthPolicies.Platform, p => p.AddAuthenticationSchemes(AuthSchemes.PlatformKey).RequireClaim(AuthSchemes.PlatformClaim))
            .AddPolicy(AuthPolicies.ApiKeyOnly, p => p.AddAuthenticationSchemes(AuthSchemes.ApiKey).RequireClaim(AuthSchemes.TenantClaim));
        return services;
    }
}
