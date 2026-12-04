namespace SunatBilling.Application.Abstractions;

public sealed record Issuer(
    string Ruc,
    string LegalName,
    string? TradeName,
    string Ubigeo,
    string Department,
    string Province,
    string District,
    string? Urbanization,
    string AddressLine)
{
    public static Issuer From(Tenant tenant) => new(
        tenant.Ruc, tenant.LegalName, tenant.TradeName, tenant.Ubigeo, tenant.Department, tenant.Province,
        tenant.District, tenant.Urbanization, tenant.AddressLine);
}
