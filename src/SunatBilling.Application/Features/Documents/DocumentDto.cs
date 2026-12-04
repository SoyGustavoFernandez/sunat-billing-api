using System.Text.Json.Serialization;

namespace SunatBilling.Application.Features.Documents;

public sealed record DocumentDto
{
    public required Guid Id { get; init; }
    public required string ExternalId { get; init; }
    public required string DocumentType { get; init; }
    public required string Series { get; init; }
    public required int Number { get; init; }
    public required string FullNumber { get; init; }
    public required DateOnly IssueDate { get; init; }
    public required string Currency { get; init; }
    public required string Status { get; init; }
    public required TotalsDto Totals { get; init; }
    public required string DigestValue { get; init; }
    public required string QrContent { get; init; }
    public SunatDto? Sunat { get; init; }
    public ErrorDto? Error { get; init; }
    public AffectedDocumentDto? AffectedDocument { get; init; }
    public required DocumentLinksDto Links { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required DateTime UpdatedAt { get; init; }

    // Only in the answers of the issue operations, left out when there is nothing to warn about
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<WarningDto>? Warnings { get; init; }
}
