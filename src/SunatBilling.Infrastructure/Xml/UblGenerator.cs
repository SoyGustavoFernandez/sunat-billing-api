using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SunatBilling.Domain.Taxes;
using static SunatBilling.Infrastructure.Xml.UblElements;

namespace SunatBilling.Infrastructure.Xml;

public sealed partial class UblGenerator : IUblGenerator
{
    public XmlDocument Generate(DocumentContent content, Issuer issuer) => ToXmlDocument(content.DocumentType switch
    {
        DocumentTypes.CreditNote => Note(content, issuer, Ns.CreditNote, "CreditNote", "LegalMonetaryTotal", "CreditNoteLine", "CreditedQuantity"),
        DocumentTypes.DebitNote => Note(content, issuer, Ns.DebitNote, "DebitNote", "RequestedMonetaryTotal", "DebitNoteLine", "DebitedQuantity"),
        _ => Invoice(content, issuer)
    });

    // No indentation: the signed bytes must never be reformatted
    private static XmlDocument ToXmlDocument(XElement root)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.LoadXml(root.ToString(SaveOptions.DisableFormatting));
        return document;
    }

    private static XElement Invoice(DocumentContent content, Issuer issuer) => Root(
        Ns.Invoice,
        "Invoice",
        Cbc("UBLVersionID", "2.1"),
        Cbc("CustomizationID", "2.0"),
        Cbc("ID", DocumentNumbers.Format(content.Series, content.Number)),
        Cbc("IssueDate", Date(content.IssueDate)),
        Cbc("IssueTime", content.IssueTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
        new XElement(Ns.Cbc + "InvoiceTypeCode", new XAttribute("listID", "0101"), content.DocumentType),
        Legends(content),
        Cbc("DocumentCurrencyCode", content.Currency),
        SignatureReference(issuer),
        Supplier(content, issuer),
        Customer(content.Customer),
        PaymentTerms(content),
        TaxTotal(content),
        MonetaryTotal("LegalMonetaryTotal", content),
        content.Lines.Select((line, i) => Line(content, line, i + 1, "InvoiceLine", "InvoicedQuantity", true)));

    private static XElement Note(
        DocumentContent content, Issuer issuer, XNamespace ns, string root, string totalName, string lineName, string quantityName)
    {
        var note = content.Note ?? throw new InvalidOperationException("A note needs its affected document.");
        var reference = DocumentNumbers.Format(note.AffectedSeries, note.AffectedNumber);
        return Root(
            ns,
            root,
            Cbc("UBLVersionID", "2.1"),
            Cbc("CustomizationID", "2.0"),
            Cbc("ID", DocumentNumbers.Format(content.Series, content.Number)),
            Cbc("IssueDate", Date(content.IssueDate)),
            Cbc("IssueTime", content.IssueTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
            Legends(content),
            Cbc("DocumentCurrencyCode", content.Currency),
            new XElement(
                Ns.Cac + "DiscrepancyResponse",
                Cbc("ReferenceID", reference),
                Cbc("ResponseCode", note.ReasonCode),
                Cbc("Description", note.Reason)),
            new XElement(
                Ns.Cac + "BillingReference",
                new XElement(Ns.Cac + "InvoiceDocumentReference", Cbc("ID", reference), Cbc("DocumentTypeCode", note.AffectedDocumentType))),
            SignatureReference(issuer),
            Supplier(content, issuer),
            Customer(content.Customer),
            PaymentTerms(content),
            TaxTotal(content),
            MonetaryTotal(totalName, content),
            content.Lines.Select((line, i) => Line(content, line, i + 1, lineName, quantityName, false)));
    }

    private static IEnumerable<XElement> Legends(DocumentContent content)
    {
        yield return new XElement(
            Ns.Cbc + "Note",
            new XAttribute("languageLocaleID", "1000"),
            AmountInWords.Convert(content.Totals.TotalAmount, content.Currency));
        if (content.Lines.All(l => l.Amounts.TaxType == TaxType.Free))
        {
            yield return new XElement(
                Ns.Cbc + "Note",
                new XAttribute("languageLocaleID", "1002"),
                "TRANSFERENCIA GRATUITA DE UN BIEN Y/O SERVICIO PRESTADO GRATUITAMENTE");
        }
    }

    private static XElement Supplier(DocumentContent content, Issuer issuer) => new(
        Ns.Cac + "AccountingSupplierParty",
        new XElement(
            Ns.Cac + "Party",
            new XElement(Ns.Cac + "PartyIdentification", new XElement(Ns.Cbc + "ID", new XAttribute("schemeID", "6"), issuer.Ruc)),
            string.IsNullOrWhiteSpace(issuer.TradeName) ? null : new XElement(Ns.Cac + "PartyName", Cbc("Name", issuer.TradeName)),
            new XElement(
                Ns.Cac + "PartyLegalEntity",
                Cbc("RegistrationName", issuer.LegalName),
                new XElement(
                    Ns.Cac + "RegistrationAddress",
                    Cbc("ID", issuer.Ubigeo),
                    Cbc("AddressTypeCode", content.EstablishmentCode),
                    string.IsNullOrWhiteSpace(issuer.Urbanization) ? null : Cbc("CitySubdivisionName", issuer.Urbanization),
                    Cbc("CityName", issuer.Province),
                    Cbc("CountrySubentity", issuer.Department),
                    Cbc("District", issuer.District),
                    new XElement(Ns.Cac + "AddressLine", Cbc("Line", issuer.AddressLine)),
                    new XElement(Ns.Cac + "Country", Cbc("IdentificationCode", "PE"))))));

    private static XElement Customer(Customer customer) => new(
        Ns.Cac + "AccountingCustomerParty",
        new XElement(
            Ns.Cac + "Party",
            new XElement(
                Ns.Cac + "PartyIdentification",
                new XElement(Ns.Cbc + "ID", new XAttribute("schemeID", customer.DocumentType), customer.DocumentNumber)),
            new XElement(
                Ns.Cac + "PartyLegalEntity",
                Cbc("RegistrationName", customer.Name),
                string.IsNullOrWhiteSpace(customer.Address)
                    ? null
                    : new XElement(Ns.Cac + "RegistrationAddress", new XElement(Ns.Cac + "AddressLine", Cbc("Line", customer.Address))))));

    // Mandatory on invoices and on credit notes with reason 13, never on receipts or debit notes
    private static IEnumerable<XElement> PaymentTerms(DocumentContent content)
    {
        var correctsInstallments = content.DocumentType == DocumentTypes.CreditNote && content.Installments.Count > 0;
        if (content.DocumentType != DocumentTypes.Invoice && !correctsInstallments)
        {
            yield break;
        }

        if (content.Installments.Count == 0)
        {
            yield return PaymentTerm("Contado", null, content.Currency, null);
            yield break;
        }

        yield return PaymentTerm("Credito", content.Installments.Sum(i => i.Amount), content.Currency, null);
        for (var i = 0; i < content.Installments.Count; i++)
        {
            var installment = content.Installments[i];
            yield return PaymentTerm(
                string.Create(CultureInfo.InvariantCulture, $"Cuota{i + 1:000}"), installment.Amount, content.Currency, installment.DueDate);
        }
    }

    private static XElement PaymentTerm(string means, decimal? amount, string currency, DateOnly? dueDate) => new(
        Ns.Cac + "PaymentTerms",
        Cbc("ID", "FormaPago"),
        Cbc("PaymentMeansID", means),
        amount is null ? null : Money("Amount", amount.Value, currency),
        dueDate is null ? null : Cbc("PaymentDueDate", Date(dueDate.Value)));

    private static XElement TaxTotal(DocumentContent content)
    {
        var totals = content.Totals;
        var currency = content.Currency;
        var types = content.Lines.Select(l => l.Amounts.TaxType).ToHashSet();
        return new XElement(
            Ns.Cac + "TaxTotal",
            Money("TaxAmount", FreeOperationConvention.HeaderTaxAmount(totals), currency),
            types.Contains(TaxType.Taxed) ? Subtotal(totals.TaxableAmount, totals.IgvAmount, TaxScheme.Igv, currency) : null,
            types.Contains(TaxType.Exempt) ? Subtotal(totals.ExemptAmount, 0m, TaxScheme.Exempt, currency) : null,
            types.Contains(TaxType.Unaffected) ? Subtotal(totals.UnaffectedAmount, 0m, TaxScheme.Unaffected, currency) : null,
            types.Contains(TaxType.Free) ? Subtotal(totals.FreeAmount, totals.FreeIgvAmount, TaxScheme.Free, currency) : null);
    }

    private static XElement MonetaryTotal(string name, DocumentContent content) => new(
        Ns.Cac + name,
        Money("LineExtensionAmount", FreeOperationConvention.HeaderLineExtension(content.Totals), content.Currency),
        Money("TaxInclusiveAmount", content.Totals.TaxInclusiveAmount, content.Currency),
        Money("PayableAmount", content.Totals.TotalAmount, content.Currency));

    private static XElement Line(
        DocumentContent content, DocumentLine line, int number, string lineName, string quantityName, bool isInvoice)
    {
        var amounts = line.Amounts;
        var currency = content.Currency;
        var isFree = amounts.TaxType == TaxType.Free;

        // SUNAT ignores line discounts on notes, so they carry the net unit value instead
        var netPrice = !isInvoice && amounts.BaseDiscount > 0m;
        var allowance = netPrice ? null : Allowance(amounts, currency);
        var unitValue = netPrice ? Domain.Common.Money.RoundUnit(amounts.Base / amounts.Quantity) : amounts.UnitValue;
        var tax = LineTax(content, amounts);
        return new XElement(
            Ns.Cac + lineName,
            Cbc("ID", number),
            new XElement(Ns.Cbc + quantityName, new XAttribute("unitCode", line.UnitCode), Quantity(amounts.Quantity)),
            Money("LineExtensionAmount", isFree ? FreeOperationConvention.LineExtension(amounts) : amounts.Base, currency),
            new XElement(
                Ns.Cac + "PricingReference",
                new XElement(
                    Ns.Cac + "AlternativeConditionPrice",
                    Price(amounts.ReferenceUnitPrice, currency),
                    Cbc("PriceTypeCode", isFree ? FreeOperationConvention.PriceTypeCode : "01"))),

            // The UBL schema inverts these two elements between invoice lines and note lines
            isInvoice ? allowance : tax,
            isInvoice ? tax : allowance,
            Item(line),
            new XElement(Ns.Cac + "Price", Price(unitValue, currency)));
    }

    private static XElement? Allowance(LineAmounts amounts, string currency) =>
        amounts.BaseDiscount <= 0m
            ? null
            : new XElement(
                Ns.Cac + "AllowanceCharge",
                Cbc("ChargeIndicator", "false"),
                Cbc("AllowanceChargeReasonCode", "00"),
                Cbc("MultiplierFactorNumeric", Math.Round(amounts.BaseDiscount / amounts.BaseBeforeDiscount, 5, MidpointRounding.AwayFromZero)
                    .ToString("0.00###", CultureInfo.InvariantCulture)),
                Money("Amount", amounts.BaseDiscount, currency),
                Money("BaseAmount", amounts.BaseBeforeDiscount, currency));

    private static XElement LineTax(DocumentContent content, LineAmounts amounts)
    {
        var currency = content.Currency;
        var carriesRate = amounts.TaxType == TaxType.Taxed || AffectationCodes.IsTaxedFree(amounts.AffectationCode);
        var percent = carriesRate ? content.IgvRate * 100m : 0m;
        return new XElement(
            Ns.Cac + "TaxTotal",
            Money("TaxAmount", amounts.Igv, currency),
            new XElement(
                Ns.Cac + "TaxSubtotal",
                Money("TaxableAmount", amounts.Base, currency),
                Money("TaxAmount", amounts.Igv, currency),
                new XElement(
                    Ns.Cac + "TaxCategory",
                    Cbc("Percent", Amount(percent)),
                    Cbc("TaxExemptionReasonCode", amounts.AffectationCode),
                    SchemeElement(TaxScheme.For(amounts.TaxType)))));
    }

    private static XElement Item(DocumentLine line) => new(
        Ns.Cac + "Item",
        Cbc("Description", line.Description),
        string.IsNullOrWhiteSpace(line.Code) ? null : new XElement(Ns.Cac + "SellersItemIdentification", Cbc("ID", line.Code)),
        line.SunatProductCode is null
            ? null
            : new XElement(
                Ns.Cac + "CommodityClassification",
                new XElement(
                    Ns.Cbc + "ItemClassificationCode",
                    new XAttribute("listID", "UNSPSC"),
                    new XAttribute("listAgencyName", "GS1 US"),
                    new XAttribute("listName", "Item Classification"),
                    line.SunatProductCode)));
}
