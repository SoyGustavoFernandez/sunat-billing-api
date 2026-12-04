namespace SunatBilling.Application.Features.Voids;

public sealed record VoidItemRequest(Guid DocumentId, string Reason);
