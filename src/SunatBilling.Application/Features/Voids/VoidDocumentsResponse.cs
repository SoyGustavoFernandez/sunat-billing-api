namespace SunatBilling.Application.Features.Voids;

public sealed record VoidDocumentsResponse(string ExternalId, IReadOnlyList<VoidBatchDto> Batches);
