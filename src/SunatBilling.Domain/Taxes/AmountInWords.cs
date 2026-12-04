using System.Globalization;

namespace SunatBilling.Domain.Taxes;

// Spanish amount in words for legend 1000
public static class AmountInWords
{
    private static readonly string[] Units =
    [
        "CERO", "UNO", "DOS", "TRES", "CUATRO", "CINCO", "SEIS", "SIETE", "OCHO", "NUEVE", "DIEZ", "ONCE", "DOCE", "TRECE",
        "CATORCE", "QUINCE", "DIECISEIS", "DIECISIETE", "DIECIOCHO", "DIECINUEVE", "VEINTE", "VEINTIUNO", "VEINTIDOS",
        "VEINTITRES", "VEINTICUATRO", "VEINTICINCO", "VEINTISEIS", "VEINTISIETE", "VEINTIOCHO", "VEINTINUEVE"
    ];

    private static readonly string[] Tens = ["", "", "", "TREINTA", "CUARENTA", "CINCUENTA", "SESENTA", "SETENTA", "OCHENTA", "NOVENTA"];

    private static readonly string[] Hundreds =
    [
        "", "CIENTO", "DOSCIENTOS", "TRESCIENTOS", "CUATROCIENTOS", "QUINIENTOS", "SEISCIENTOS", "SETECIENTOS", "OCHOCIENTOS", "NOVECIENTOS"
    ];

    public static string Convert(decimal amount, string currency)
    {
        var whole = (long)decimal.Truncate(amount);
        var cents = (int)((amount - whole) * 100m);
        var name = currency == "USD" ? "DOLARES AMERICANOS" : "SOLES";
        return string.Create(CultureInfo.InvariantCulture, $"SON {Words(whole)} CON {cents:00}/100 {name}");
    }

    private static string Words(long value) => value switch
    {
        < 30 => Units[value],
        < 100 => Tens[value / 10] + (value % 10 == 0 ? string.Empty : " Y " + Units[value % 10]),
        100 => "CIEN",
        < 1000 => Hundreds[value / 100] + Rest(value % 100),
        < 2000 => "MIL" + Rest(value % 1000),
        < 1_000_000 => Apocope(Words(value / 1000)) + " MIL" + Rest(value % 1000),
        < 2_000_000 => "UN MILLON" + Rest(value % 1_000_000),
        _ => Apocope(Words(value / 1_000_000)) + " MILLONES" + Rest(value % 1_000_000)
    };

    private static string Rest(long value) => value == 0 ? string.Empty : " " + Words(value);

    private static string Apocope(string words) => words.EndsWith("UNO", StringComparison.Ordinal) ? words[..^1] : words;
}
