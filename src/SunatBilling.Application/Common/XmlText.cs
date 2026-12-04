using System.Xml;

namespace SunatBilling.Application.Common;

public static class XmlText
{
    // SUNAT rejects or observes line breaks in its single line fields, so no control or separator character passes
    public static bool IsSingleLine(string? value) =>
        value is null || (IsSafe(value) && !value.Any(c => char.IsControl(c) || c is (char)0x2028 or (char)0x2029));

    // Names need three characters as sent to SUNAT (2022, 4338, 4092, 4094), blank ones are left to the required rules
    public static bool IsName(string? value) => IsSingleLine(value) && (string.IsNullOrWhiteSpace(value) || value.Trim().Length >= 3);

    // False for characters XML 1.0 can not carry, and for U+FFFD or C1 controls, which only come from a broken decoding
    public static bool IsSafe(string? value)
    {
        if (value is null)
        {
            return true;
        }

        var i = 0;
        while (i < value.Length)
        {
            if (XmlConvert.IsXmlChar(value[i]) && value[i] is not ((>= (char)0x80 and <= (char)0x9F) or (char)0xFFFD))
            {
                i++;
            }
            else if (i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], value[i]))
            {
                i += 2;
            }
            else
            {
                return false;
            }
        }

        return true;
    }
}
