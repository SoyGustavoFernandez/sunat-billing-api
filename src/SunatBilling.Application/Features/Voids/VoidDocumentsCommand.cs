namespace SunatBilling.Application.Features.Voids;

public sealed record VoidDocumentsCommand : IRequest<Result<VoidDocumentsResult>>
{
    public string ExternalId { get; init; } = string.Empty;
    public IReadOnlyList<VoidItemRequest>? Documents { get; init; }
}
