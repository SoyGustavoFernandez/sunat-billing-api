using System.Globalization;
using System.Text;

namespace SunatBilling.Domain.Documents;

// 0000 is the fiscal address of the RUC, annex establishments use the code declared to SUNAT (0001, 0002...)
public static class EstablishmentCodes
{
    public const string Main = "0000";

    // True when the address is the fiscal line, optionally followed by parts of its district and region
    public static bool IsFiscalAddress(string address, string fiscalLine, params string?[] fiscalTail)
    {
        var words = Words(address);
        var line = Words(fiscalLine);
        var tail = fiscalTail.SelectMany(Words).ToHashSet(StringComparer.Ordinal);
        return words.Count >= line.Count && words.Take(line.Count).SequenceEqual(line) && words.Skip(line.Count).All(tail.Contains);
    }

    public static bool IsSameAddress(string first, string second) => Words(first).SequenceEqual(Words(second));

    // Case, accents, punctuation and the ordinal signs of "Nº" or "N°" do not make two addresses different
    private static List<string> Words(string? value)
    {
        var text = new StringBuilder();
        foreach (var c in (value ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                // The ordinal indicators count as letters, unlike the degree sign people type in their place
                text.Append(char.IsLetterOrDigit(c) && c is not ('\u00BA' or '\u00AA') ? char.ToUpperInvariant(c) : ' ');
            }
        }

        return [.. text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }
}
