using SunatBilling.Domain.Enums;

namespace SunatBilling.Domain.Taxes;

// Catalog 07
public static class AffectationCodes
{
    public const string Taxed = "10";
    public const string Exempt = "20";
    public const string Unaffected = "30";
    public const string DefaultFree = "15";

    private static readonly HashSet<string> TaxedFree = ["11", "12", "13", "14", "15", "16"];
    private static readonly HashSet<string> OtherFree = ["21", "31", "32", "33", "34", "35", "36"];

    public static bool IsValidFree(string code) => TaxedFree.Contains(code) || OtherFree.Contains(code);

    public static bool IsTaxedFree(string code) => TaxedFree.Contains(code);

    public static string For(TaxType taxType, string? freeCode) => taxType switch
    {
        TaxType.Taxed => Taxed,
        TaxType.Exempt => Exempt,
        TaxType.Unaffected => Unaffected,
        _ => freeCode ?? DefaultFree
    };
}
