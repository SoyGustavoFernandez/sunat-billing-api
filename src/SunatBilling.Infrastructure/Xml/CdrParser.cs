using System.Xml;
using System.Xml.Linq;

namespace SunatBilling.Infrastructure.Xml;

public sealed class CdrParser(IZipPackager zip) : ICdrParser
{
    public CdrResult Parse(byte[] cdrZip)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(zip.UnpackSingleXml(cdrZip)), settings);
        var root = XDocument.Load(reader).Root ?? throw new InvalidDataException("Empty CDR.");

        var response = root.Element(Ns.Cac + "DocumentResponse")?.Element(Ns.Cac + "Response")
            ?? throw new InvalidDataException("The CDR has no response.");
        var code = response.Element(Ns.Cbc + "ResponseCode")?.Value.Trim()
            ?? throw new InvalidDataException("The CDR has no response code.");

        return new CdrResult(
            code,
            response.Element(Ns.Cbc + "Description")?.Value.Trim() ?? string.Empty,
            response.Element(Ns.Cbc + "ReferenceID")?.Value.Trim(),
            root.Elements(Ns.Cbc + "Note").Select(n => n.Value.Trim()).ToList());
    }
}
