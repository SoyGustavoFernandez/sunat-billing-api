using SunatBilling.Domain.Documents;

namespace SunatBilling.Domain.Sunat;

public static class SunatFileNames
{
    public static string Document(string ruc, string documentType, string series, int number) =>
        $"{ruc}-{documentType}-{DocumentNumbers.Format(series, number)}";

    // The identifier already carries kind, date and sequence, e.g. RA-20261203-1
    public static string Batch(string ruc, string identifier) => $"{ruc}-{identifier}";
}
