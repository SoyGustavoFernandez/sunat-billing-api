namespace SunatBilling.Application.Features.Tenants;

public sealed record RotateApiKeyResponse(string ApiKey, DateTime PreviousKeyExpiresAt);
