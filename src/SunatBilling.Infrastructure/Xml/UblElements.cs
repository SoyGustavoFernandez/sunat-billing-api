using System.Globalization;
using System.Xml.Linq;

namespace SunatBilling.Infrastructure.Xml;

// Small builders shared by every document kind
internal static class UblElements
{
    public const string SignatureId = "SignatureSP";

    public static string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static string Unit(decimal value) => value.ToString("0.00########", CultureInfo.InvariantCulture);

    public static string Quantity(decimal value) => value.ToString("0.##########", CultureInfo.InvariantCulture);

    public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static XElement Cbc(string name, object value) => new(Ns.Cbc + name, value);

    public static XElement Money(string name, decimal value, string currency) =>
        new(Ns.Cbc + name, new XAttribute("currencyID", currency), Amount(value));

    public static XElement Price(decimal value, string currency) =>
        new(Ns.Cbc + "PriceAmount", new XAttribute("currencyID", currency), Unit(value));

    public static XElement Root(XNamespace ns, string name, params object?[] content) => new(
        ns + name,
        new XAttribute(XNamespace.Xmlns + "cac", Ns.Cac),
        new XAttribute(XNamespace.Xmlns + "cbc", Ns.Cbc),
        new XAttribute(XNamespace.Xmlns + "ext", Ns.Ext),
        ns == Ns.Voided || ns == Ns.Summary ? new XAttribute(XNamespace.Xmlns + "sac", Ns.Sac) : null,
        new XElement(Ns.Ext + "UBLExtensions", new XElement(Ns.Ext + "UBLExtension", new XElement(Ns.Ext + "ExtensionContent"))),
        content);

    public static XElement SignatureReference(Issuer issuer) => new(
        Ns.Cac + "Signature",
        Cbc("ID", "SIGN" + issuer.Ruc),
        new XElement(
            Ns.Cac + "SignatoryParty",
            new XElement(Ns.Cac + "PartyIdentification", Cbc("ID", issuer.Ruc)),
            new XElement(Ns.Cac + "PartyName", Cbc("Name", issuer.LegalName))),
        new XElement(
            Ns.Cac + "DigitalSignatureAttachment",
            new XElement(Ns.Cac + "ExternalReference", Cbc("URI", "#" + SignatureId))));

    public static XElement SchemeElement(TaxScheme scheme) => new(
        Ns.Cac + "TaxScheme",
        Cbc("ID", scheme.Id),
        Cbc("Name", scheme.Name),
        Cbc("TaxTypeCode", scheme.TypeCode));

    public static XElement Subtotal(decimal? taxable, decimal tax, TaxScheme scheme, string currency, decimal? percent = null) => new(
        Ns.Cac + "TaxSubtotal",
        taxable is null ? null : Money("TaxableAmount", taxable.Value, currency),
        Money("TaxAmount", tax, currency),
        new XElement(Ns.Cac + "TaxCategory", percent is null ? null : Cbc("Percent", Amount(percent.Value)), SchemeElement(scheme)));
}
