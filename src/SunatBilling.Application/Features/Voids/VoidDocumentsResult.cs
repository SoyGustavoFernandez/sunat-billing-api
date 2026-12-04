namespace SunatBilling.Application.Features.Voids;

public sealed record VoidDocumentsResult(string ExternalId, IReadOnlyList<VoidBatchDto> Batches, bool Replayed);
