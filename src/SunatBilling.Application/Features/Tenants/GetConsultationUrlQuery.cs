namespace SunatBilling.Application.Features.Tenants;

public sealed record GetConsultationUrlQuery : IRequest<Result<ConsultationUrlDto>>;
