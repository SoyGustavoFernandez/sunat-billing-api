namespace SunatBilling.Application.Features.Tenants;

public sealed record RegisterTenantCommand(
    string Ruc,
    string LegalName,
    string? TradeName,
    AddressInput Address,
    SolInput Sol,
    CertificateInput Certificate) : IRequest<Result<RegisterTenantResponse>>;
