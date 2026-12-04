using SunatBilling.Application.Features.Documents;

namespace SunatBilling.Application.Features.Voids;

public sealed record VoidBatchDto
{
    public required Guid Id { get; init; }
    public required string ExternalId { get; init; }
    public required string Kind { get; init; }
    public required string Identifier { get; init; }
    public required DateOnly ReferenceDate { get; init; }
    public required string Status { get; init; }
    public string? Ticket { get; init; }
    public SunatDto? Sunat { get; init; }
    public ErrorDto? Error { get; init; }
    public required IReadOnlyList<Guid> DocumentIds { get; init; }
    public required VoidLinksDto Links { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required DateTime UpdatedAt { get; init; }
}
