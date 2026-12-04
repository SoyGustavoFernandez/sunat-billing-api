using System.Formats.Asn1;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace SunatBilling.Infrastructure.Security;

// RUC numbers a subject declares in OU, serialNumber or organizationIdentifier
public static partial class CertificateSubject
{
    private static readonly HashSet<string> Attributes = ["2.5.4.11", "2.5.4.5", "2.5.4.97"];

    public static IReadOnlyList<string> Rucs(X500DistinguishedName subject)
    {
        var rucs = new List<string>();
        var names = new AsnReader(subject.RawData, AsnEncodingRules.BER).ReadSequence();
        while (names.HasData)
        {
            var set = names.ReadSetOf(skipSortOrderValidation: true);
            while (set.HasData)
            {
                var attribute = set.ReadSequence();
                if (!Attributes.Contains(attribute.ReadObjectIdentifier()))
                {
                    continue;
                }

                var tag = attribute.PeekTag();
                if (tag.TagClass != TagClass.Universal)
                {
                    continue;
                }

                var match = Ruc().Match(attribute.ReadCharacterString((UniversalTagNumber)tag.TagValue).Trim());
                if (match.Success)
                {
                    rucs.Add(match.Groups[1].Value);
                }
            }
        }

        return rucs;
    }

    [GeneratedRegex(@"^(?:(?:VAT|NTR)PE-|(?:PN)?RUC[\s:=#.\-]*)?([0-9]{11})\z", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Ruc();
}
