using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using Microsoft.Extensions.Options;

namespace SunatBilling.Infrastructure.Xml;

// Enveloped XMLDSig placed in ext:UBLExtensions/ext:UBLExtension/ext:ExtensionContent
public sealed class XmlSigner(IOptions<SignatureOptions> options) : IXmlSigner
{
    public SignedXmlResult Sign(XmlDocument xml, X509Certificate2 certificate)
    {
        var settings = options.Value;
        var exclusive = settings.Canonicalization == "Exclusive";
        using var key = certificate.GetRSAPrivateKey() ?? throw new CryptographicException("The certificate has no RSA private key.");

        var signedXml = new SignedXml(xml) { SigningKey = key };
        signedXml.Signature.Id = UblElements.SignatureId;
        signedXml.SignedInfo!.CanonicalizationMethod = exclusive ? SignedXml.XmlDsigExcC14NTransformUrl : SignedXml.XmlDsigC14NTransformUrl;

        // SHA-1 stays available only as a configuration fallback in case SUNAT rejects SHA-256
        signedXml.SignedInfo.SignatureMethod = settings.SignatureAlgorithm == "RsaSha1" ? SignedXml.XmlDsigRSASHA1Url : SignedXml.XmlDsigRSASHA256Url;

        var reference = new Reference(string.Empty)
        {
            DigestMethod = settings.DigestAlgorithm == "Sha1" ? SignedXml.XmlDsigSHA1Url : SignedXml.XmlDsigSHA256Url
        };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        if (exclusive)
        {
            reference.AddTransform(new XmlDsigExcC14NTransform());
        }

        signedXml.AddReference(reference);
        var keyInfo = new KeyInfo();
        keyInfo.AddClause(new KeyInfoX509Data(certificate));
        signedXml.KeyInfo = keyInfo;
        signedXml.ComputeSignature();

        var container = xml.GetElementsByTagName("ExtensionContent", Ns.Ext.NamespaceName)[0]
            ?? throw new InvalidOperationException("The document has no signature container.");
        container.AppendChild(xml.ImportNode(signedXml.GetXml(), true));

        return new SignedXmlResult(Serialize(xml), Convert.ToBase64String(reference.DigestValue!));
    }

    private static byte[] Serialize(XmlDocument xml)
    {
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = StrictUtf8.Instance, Indent = false }))
        {
            xml.Save(writer);
        }

        return stream.ToArray();
    }
}
