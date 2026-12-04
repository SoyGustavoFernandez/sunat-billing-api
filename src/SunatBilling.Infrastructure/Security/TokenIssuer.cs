using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SunatBilling.Infrastructure.Security;

public sealed class TokenIssuer(IOptions<AuthOptions> options, TimeProvider time) : ITokenIssuer
{
    public IssuedToken Issue(Guid tenantId, Guid apiKeyId)
    {
        var settings = options.Value;
        var now = time.GetUtcNow().UtcDateTime;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.JwtIssuer,
            Audience = settings.JwtAudience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(settings.JwtLifetimeMinutes),
            Claims = new Dictionary<string, object> { ["sub"] = apiKeyId.ToString(), ["tid"] = tenantId.ToString() },
            SigningCredentials = new SigningCredentials(SigningKey(settings), SecurityAlgorithms.HmacSha256)
        });

        return new IssuedToken(token, "Bearer", settings.JwtLifetimeMinutes * 60);
    }

    public static SymmetricSecurityKey SigningKey(AuthOptions settings) => new(Encoding.UTF8.GetBytes(settings.JwtSigningKey));
}
