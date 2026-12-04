using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Documents;

public static class PdfFormats
{
    // An absent value means A4, null is returned for any unknown one
    public static PdfFormat? Parse(string? value) => value?.ToLowerInvariant() switch
    {
        null or "a4" => PdfFormat.A4,
        "ticket80" => PdfFormat.Ticket80,
        "ticket58" => PdfFormat.Ticket58,
        _ => null
    };
}
