namespace SunatBilling.Application.Features.Tenants;

public sealed record AddressInput(
    string Ubigeo,
    string Department,
    string Province,
    string District,
    string? Urbanization,
    string AddressLine,
    string? EstablishmentCode);
