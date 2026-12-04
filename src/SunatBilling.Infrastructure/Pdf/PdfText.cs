using System.Globalization;
using System.Text;

namespace SunatBilling.Infrastructure.Pdf;

// Cleans text before printing, a character the font lacks would show as an empty box
internal static class PdfText
{
    private const char Missing = '?';

    public static string Clean(string value, Func<int, bool> hasGlyph)
    {
        var result = new StringBuilder(value.Length);

        // Composed form, so an accent sent apart from its letter is not drawn out of place
        foreach (var rune in value.ReplaceLineEndings("\n").Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (rune.Value is '\n' or '\t')
            {
                result.Append((char)rune.Value);
            }
            else if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.SpaceSeparator)
            {
                // Wide and other special spaces have no glyph in many fonts
                result.Append(' ');
            }
            else if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format))
            {
                result.Append(rune.IsBmp && hasGlyph(rune.Value) ? (char)rune.Value : Missing);
            }
        }

        return result.ToString();
    }
}
