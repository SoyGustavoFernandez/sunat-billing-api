using System.Globalization;
using SunatBilling.Domain.Documents;

namespace SunatBilling.Domain.Sunat;

public static class QrContent
{
    // Field order defined by SUNAT, missing customer fields stay empty
    public static string Build(string ruc, DocumentContent content, string digestValue)
    {
        var anonymous = content.Customer.DocumentNumber == "00000000";
        return string.Join(
            '|',
            ruc,
            content.DocumentType,
            content.Series,
            content.Number.ToString(CultureInfo.InvariantCulture),
            content.Totals.IgvAmount.ToString("0.00", CultureInfo.InvariantCulture),
            content.Totals.TotalAmount.ToString("0.00", CultureInfo.InvariantCulture),
            content.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            anonymous ? string.Empty : content.Customer.DocumentType,
            anonymous ? string.Empty : content.Customer.DocumentNumber,
            digestValue) + "|";
    }
}
