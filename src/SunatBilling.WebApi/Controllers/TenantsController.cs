using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SunatBilling.Application.Features.Tenants;
using SunatBilling.WebApi.Authentication;
using SunatBilling.WebApi.Infrastructure;

namespace SunatBilling.WebApi.Controllers;

[ApiController]
[Route("api/v1/tenants")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
public sealed class TenantsController(ISender sender) : ControllerBase
{
    private const int CertificateBodyLimit = 128 * 1024;

    /// <summary>Registers a tenant with its certificate and SOL credentials, the API key is shown once.</summary>
    [HttpPost]
    [Authorize(AuthPolicies.Platform)]
    [EnableRateLimiting(RateLimitPolicies.Registration)]
    [RequestSizeLimit(CertificateBodyLimit)]
    [ProducesResponseType<RegisterTenantResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    public async Task<IActionResult> Register(RegisterTenantCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>Active signing certificate of the caller and when it expires.</summary>
    [HttpGet("me/certificate")]
    [ProducesResponseType<CertificateStatusDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetCertificate(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetCertificateQuery(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>Replaces the signing certificate.</summary>
    [HttpPut("me/certificate")]
    [RequestSizeLimit(CertificateBodyLimit)]
    [ProducesResponseType<CertificateResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    public async Task<IActionResult> UpdateCertificate(UpdateCertificateCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>Replaces the SOL credentials.</summary>
    [HttpPut("me/credentials")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    public async Task<IActionResult> UpdateCredentials(UpdateCredentialsCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error);
    }

    /// <summary>Consultation page the caller stored, null when the PDF uses the configured fallback.</summary>
    [HttpGet("me/consultation-url")]
    [ProducesResponseType<ConsultationUrlDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConsultationUrl(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetConsultationUrlQuery(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>Sets the consultation page printed on the PDF, https only outside Development.</summary>
    [HttpPut("me/consultation-url")]
    [ProducesResponseType<ConsultationUrlDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    public async Task<IActionResult> UpdateConsultationUrl(UpdateConsultationUrlCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>Removes the stored consultation page.</summary>
    [HttpDelete("me/consultation-url")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteConsultationUrl(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new DeleteConsultationUrlCommand(), cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error);
    }

    /// <summary>Creates a new API key, the one used to call expires in 24 hours.</summary>
    [HttpPost("me/api-keys/rotate")]
    [Authorize(AuthPolicies.ApiKeyOnly)]
    [ProducesResponseType<RotateApiKeyResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RotateApiKey(CancellationToken cancellationToken)
    {
        var keyId = Guid.Parse(User.FindFirst(AuthSchemes.ApiKeyClaim)!.Value);
        var result = await sender.Send(new RotateApiKeyCommand(keyId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }
}
