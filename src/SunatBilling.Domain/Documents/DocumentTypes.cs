namespace SunatBilling.Domain.Documents;

public static class DocumentTypes
{
    public const string Invoice = "01";
    public const string Receipt = "03";
    public const string CreditNote = "07";
    public const string DebitNote = "08";

    public static bool IsNote(string documentType) => documentType is CreditNote or DebitNote;
}
