using System.Globalization;

namespace SunatBilling.Domain.Documents;

// The only written form of a document identifier: serie and number without leading zeros
public static class DocumentNumbers
{
    public static string Format(string series, int number) => string.Create(CultureInfo.InvariantCulture, $"{series}-{number}");
}
