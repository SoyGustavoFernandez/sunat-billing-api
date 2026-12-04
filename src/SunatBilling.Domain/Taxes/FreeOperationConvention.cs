using SunatBilling.Domain.Common;

namespace SunatBilling.Domain.Taxes;

// Single place for the unverified rules about gratuitous operations (Greenter convention), SUNAT Beta decides
public static class FreeOperationConvention
{
    // cac:Price/cbc:PriceAmount of a gratuitous line
    public const decimal UnitValue = 0m;

    // cbc:PriceTypeCode that carries the reference value (catalog 16)
    public const string PriceTypeCode = "02";

    // cbc:LineExtensionAmount of a gratuitous line
    public static decimal LineExtension(LineAmounts line) => line.Base;

    // Referential IGV reported in the 9996 subtotal, never added to the payable amount
    public static decimal ReferentialIgv(decimal referenceBase, string affectationCode, decimal igvRate) =>
        AffectationCodes.IsTaxedFree(affectationCode) ? Money.Round(referenceBase * igvRate) : 0m;

    // cac:TaxTotal/cbc:TaxAmount leaves the referential IGV out
    public static decimal HeaderTaxAmount(DocumentTotals totals) => totals.IgvAmount;

    // cac:LegalMonetaryTotal/cbc:LineExtensionAmount leaves gratuitous values out
    public static decimal HeaderLineExtension(DocumentTotals totals) => totals.LineExtensionAmount;
}
