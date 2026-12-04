using System.Xml;
using System.Xml.Linq;
using static SunatBilling.Infrastructure.Xml.UblElements;

namespace SunatBilling.Infrastructure.Xml;

public sealed partial class UblGenerator
{
    // Catalog 19: voided
    private const string VoidedCondition = "3";

    public XmlDocument GenerateVoid(VoidContent content, Issuer issuer)
    {
        var isSummary = content.Kind == VoidBatchKind.RC;
        return ToXmlDocument(Root(
            isSummary ? Ns.Summary : Ns.Voided,
            isSummary ? "SummaryDocuments" : "VoidedDocuments",
            Cbc("UBLVersionID", "2.0"),
            Cbc("CustomizationID", isSummary ? "1.1" : "1.0"),
            Cbc("ID", content.Identifier),
            Cbc("ReferenceDate", Date(content.ReferenceDate)),
            Cbc("IssueDate", Date(content.IssueDate)),
            SignatureReference(issuer),
            new XElement(
                Ns.Cac + "AccountingSupplierParty",
                Cbc("CustomerAssignedAccountID", issuer.Ruc),
                Cbc("AdditionalAccountID", "6"),
                new XElement(Ns.Cac + "Party", new XElement(Ns.Cac + "PartyLegalEntity", Cbc("RegistrationName", issuer.LegalName)))),
            content.Lines.Select((line, i) => isSummary ? SummaryLine(line.Document, i + 1) : VoidedLine(line, i + 1))));
    }

    private static XElement VoidedLine(VoidLine line, int number) => new(
        Ns.Sac + "VoidedDocumentsLine",
        Cbc("LineID", number),
        Cbc("DocumentTypeCode", line.Document.DocumentType),
        new XElement(Ns.Sac + "DocumentSerialID", line.Document.Series),
        new XElement(Ns.Sac + "DocumentNumberID", line.Document.Number),
        new XElement(Ns.Sac + "VoidReasonDescription", line.Reason));

    private static XElement SummaryLine(DocumentContent document, int number)
    {
        var currency = document.Currency;
        var totals = document.Totals;
        return new XElement(
            Ns.Sac + "SummaryDocumentsLine",
            Cbc("LineID", number),
            Cbc("DocumentTypeCode", document.DocumentType),
            Cbc("ID", DocumentNumbers.Format(document.Series, document.Number)),
            new XElement(
                Ns.Cac + "AccountingCustomerParty",
                Cbc("CustomerAssignedAccountID", document.Customer.DocumentNumber),
                Cbc("AdditionalAccountID", document.Customer.DocumentType)),
            document.Note is null
                ? null
                : new XElement(
                    Ns.Cac + "BillingReference",
                    new XElement(
                        Ns.Cac + "InvoiceDocumentReference",
                        Cbc("ID", DocumentNumbers.Format(document.Note.AffectedSeries, document.Note.AffectedNumber)),
                        Cbc("DocumentTypeCode", document.Note.AffectedDocumentType))),
            new XElement(Ns.Cac + "Status", Cbc("ConditionCode", VoidedCondition)),
            new XElement(Ns.Sac + "TotalAmount", new XAttribute("currencyID", currency), Amount(totals.TotalAmount)),
            BillingPayment(totals.TaxableAmount, "01", currency),
            BillingPayment(totals.ExemptAmount, "02", currency),
            BillingPayment(totals.UnaffectedAmount, "03", currency),
            BillingPayment(totals.FreeAmount, "05", currency),
            new XElement(
                Ns.Cac + "TaxTotal",
                Money("TaxAmount", totals.IgvAmount, currency),

                // SUNAT rejects the summary (2992) when the IGV rate is missing
                Subtotal(null, totals.IgvAmount, TaxScheme.Igv, currency, document.IgvRate * 100m)));
    }

    private static XElement? BillingPayment(decimal amount, string type, string currency) =>
        amount == 0m ? null : new XElement(Ns.Sac + "BillingPayment", Money("PaidAmount", amount, currency), Cbc("InstructionID", type));
}
