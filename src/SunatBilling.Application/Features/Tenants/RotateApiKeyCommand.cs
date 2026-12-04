namespace SunatBilling.Application.Features.Tenants;

public sealed record RotateApiKeyCommand(Guid CurrentApiKeyId) : IRequest<Result<RotateApiKeyResponse>>;
