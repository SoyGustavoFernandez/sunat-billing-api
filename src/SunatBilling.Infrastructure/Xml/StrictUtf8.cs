using System.Text;

namespace SunatBilling.Infrastructure.Xml;

// UTF-8 without BOM that fails instead of replacing what it can not encode or decode
public static class StrictUtf8
{
    public static readonly UTF8Encoding Instance = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
}
