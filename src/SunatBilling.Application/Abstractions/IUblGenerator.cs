using System.Xml;

namespace SunatBilling.Application.Abstractions;

public interface IUblGenerator
{
    // Invoice, CreditNote or DebitNote according to the document type
    XmlDocument Generate(DocumentContent content, Issuer issuer);

    // VoidedDocuments or SummaryDocuments according to the batch kind
    XmlDocument GenerateVoid(VoidContent content, Issuer issuer);
}
