namespace SunatBilling.Infrastructure.Xml;

// Catalog 05
internal sealed record TaxScheme(string Id, string Name, string TypeCode)
{
    public static readonly TaxScheme Igv = new("1000", "IGV", "VAT");
    public static readonly TaxScheme Free = new("9996", "GRA", "FRE");
    public static readonly TaxScheme Exempt = new("9997", "EXO", "VAT");
    public static readonly TaxScheme Unaffected = new("9998", "INA", "FRE");

    public static TaxScheme For(TaxType type) => type switch
    {
        TaxType.Exempt => Exempt,
        TaxType.Unaffected => Unaffected,
        TaxType.Free => Free,
        _ => Igv
    };
}
