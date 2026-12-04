using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Documents;

// A document declared as 0000 belongs to the fiscal address, so its branch can not print a different one
internal static class FiscalBranchRule
{
    public static async Task<Error?> CheckAsync(
        IApplicationDbContext db, Guid tenantId, string? declaredCode, string? address, CancellationToken cancellationToken)
    {
        if (declaredCode != EstablishmentCodes.Main || string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var tenant = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenantId, cancellationToken);
        return EstablishmentCodes.IsFiscalAddress(
            address, tenant.AddressLine, tenant.Urbanization, tenant.District, tenant.Province, tenant.Department)
            ? null
            : Error.Validation(
                "Document.Branch.EstablishmentCode.NotFiscalAddress",
                "0000 is the fiscal address, send the annex code of this branch (0001, 0002...).");
    }
}
