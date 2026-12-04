using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Features.Auth;
using SunatBilling.WebApi.Authentication;
using SunatBilling.WebApi.Infrastructure;

namespace SunatBilling.WebApi.Controllers;

[ApiController]
[Route("api/v1/auth")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
public sealed class AuthController(ISender sender) : ControllerBase
{
    /// <summary>Exchanges an API key for a short lived JWT.</summary>
    [HttpPost("token")]
    [Authorize(AuthPolicies.ApiKeyOnly)]
    [EnableRateLimiting(RateLimitPolicies.Token)]
    [ProducesResponseType<IssuedToken>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Token(CancellationToken cancellationToken)
    {
        var keyId = Guid.Parse(User.FindFirst(AuthSchemes.ApiKeyClaim)!.Value);
        var result = await sender.Send(new IssueTokenCommand(keyId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }
}
