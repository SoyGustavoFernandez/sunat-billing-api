using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Documents;

// Derived from the stored content, so a replay carries the same warning as the first answer
public static class BranchWarnings
{
    public const string MissingCode = "Document.Branch.EstablishmentCode.Missing";

    private const string MissingCodeMessage =
        "El comprobante usa el establecimiento 0000 (domicilio fiscal), pero la dirección de la sucursal es distinta. "
        + "Si es un local anexo, envía branch.establishmentCode con su código (0001, 0002...) en tus próximas emisiones.";

    public static IReadOnlyList<WarningDto>? For(DocumentContent content, Issuer issuer) =>
        content.EstablishmentCode == EstablishmentCodes.Main && content.Branch?.Address is { } address
        && !EstablishmentCodes.IsFiscalAddress(
            address, issuer.AddressLine, issuer.Urbanization, issuer.District, issuer.Province, issuer.Department)
            ? [new WarningDto(MissingCode, MissingCodeMessage)]
            : null;
}
