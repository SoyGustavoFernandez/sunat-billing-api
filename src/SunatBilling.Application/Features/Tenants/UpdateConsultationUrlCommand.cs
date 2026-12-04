namespace SunatBilling.Application.Features.Tenants;

public sealed record UpdateConsultationUrlCommand(string? ConsultationUrl) : IRequest<Result<ConsultationUrlDto>>;
