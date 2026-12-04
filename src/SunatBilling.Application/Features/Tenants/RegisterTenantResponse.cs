namespace SunatBilling.Application.Features.Tenants;

public sealed record RegisterTenantResponse(Guid TenantId, string Ruc, string ApiKey, CertificateResponse Certificate, DateTime CreatedAt);
