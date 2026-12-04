using MediatR;
using Microsoft.AspNetCore.Mvc;
using SunatBilling.Application.Features.Documents;
using SunatBilling.Domain.Common;
using SunatBilling.Domain.Enums;
using SunatBilling.WebApi.Infrastructure;

namespace SunatBilling.WebApi.Controllers;

[ApiController]
[Route("api/v1/documents")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
public sealed class DocumentsController(ISender sender) : ControllerBase
{
    /// <summary>Issues an invoice (01) or receipt (03). Always read the status of the response.</summary>
    /// <remarks>A branch left on establishment 0000 with a non fiscal address answers warnings[] with Document.Branch.EstablishmentCode.Missing, apart from sunat.notes.</remarks>
    [HttpPost("invoices")]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Invoice(IssueInvoiceCommand command, CancellationToken cancellationToken) =>
        Issued(await sender.Send(command, cancellationToken));

    /// <summary>Issues a credit note (07).</summary>
    /// <remarks>A branch left on establishment 0000 with a non fiscal address answers warnings[] with Document.Branch.EstablishmentCode.Missing, apart from sunat.notes.</remarks>
    [HttpPost("credit-notes")]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> CreditNote(IssueCreditNoteCommand command, CancellationToken cancellationToken) =>
        Issued(await sender.Send(command, cancellationToken));

    /// <summary>Issues a debit note (08).</summary>
    /// <remarks>A branch left on establishment 0000 with a non fiscal address answers warnings[] with Document.Branch.EstablishmentCode.Missing, apart from sunat.notes.</remarks>
    [HttpPost("debit-notes")]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> DebitNote(IssueDebitNoteCommand command, CancellationToken cancellationToken) =>
        Issued(await sender.Send(command, cancellationToken));

    /// <summary>Returns the stored state of a document.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<DocumentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetDocumentQuery(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>Signed XML as it was sent.</summary>
    [HttpGet("{id:guid}/xml")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/xml")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Xml(Guid id, CancellationToken cancellationToken) =>
        Download(await sender.Send(new GetDocumentFileQuery(id, FileKind.Xml), cancellationToken));

    /// <summary>CDR ZIP returned by SUNAT.</summary>
    [HttpGet("{id:guid}/cdr")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/zip")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Cdr(Guid id, CancellationToken cancellationToken) =>
        Download(await sender.Send(new GetDocumentFileQuery(id, FileKind.Cdr), cancellationToken));

    /// <summary>Printed representation with QR, on A4 or on a thermal ticket of 80 mm or 58 mm.</summary>
    /// <param name="id">Document id.</param>
    /// <param name="format">a4 (default), ticket80 or ticket58, any other value answers 400 Document.Pdf.Format.Invalid.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    [HttpGet("{id:guid}/pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Pdf(Guid id, [FromQuery] string? format, CancellationToken cancellationToken) =>
        Download(await sender.Send(new GetDocumentPdfQuery(id, format), cancellationToken));

    private IActionResult Issued(Result<IssueDocumentResult> result)
    {
        if (result.IsFailure)
        {
            return this.ToProblem(result.Error);
        }

        var document = result.Value.Document;
        if (result.Value.Replayed)
        {
            return Ok(document);
        }

        Response.Headers.Location = document.Links.Self;
        return StatusCode(document.Status is "Pending" or "Sending" ? StatusCodes.Status202Accepted : StatusCodes.Status201Created, document);
    }

    private IActionResult Download(Result<FileDownload> result) =>
        result.IsSuccess ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName) : this.ToProblem(result.Error);
}
