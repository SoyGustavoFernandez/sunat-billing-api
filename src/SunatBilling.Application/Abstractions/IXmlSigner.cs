using System.Security.Cryptography.X509Certificates;
using System.Xml;

namespace SunatBilling.Application.Abstractions;

public interface IXmlSigner
{
    SignedXmlResult Sign(XmlDocument xml, X509Certificate2 certificate);
}
