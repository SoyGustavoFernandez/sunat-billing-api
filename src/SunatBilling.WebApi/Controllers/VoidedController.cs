using MediatR;
using Microsoft.AspNetCore.Mvc;
using SunatBilling.Application.Features.Voids;
using SunatBilling.WebApi.Infrastructure;

namespace SunatBilling.WebApi.Controllers;

[ApiController]
[Route("api/v1/documents/voided")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
public sealed class VoidedController(ISender sender) : ControllerBase
{
    /// <summary>Voids documents: RA for invoices, daily summary for receipts.</summary>
    [HttpPost]
    [ProducesResponseType<VoidDocumentsResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<VoidDocumentsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Create(VoidDocumentsCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        if (result.IsFailure)
        {
            return this.ToProblem(result.Error);
        }

        var body = new VoidDocumentsResponse(result.Value.ExternalId, result.Value.Batches);
        return result.Value.Replayed ? Ok(body) : StatusCode(StatusCodes.Status202Accepted, body);
    }

    /// <summary>Stored state of a void batch and its ticket, it does not call SUNAT.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<VoidBatchDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetVoidBatchQuery(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }
}
