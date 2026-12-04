namespace SunatBilling.Application.Features.Voids;

public sealed record GetVoidBatchQuery(Guid Id) : IRequest<Result<VoidBatchDto>>;
