namespace SunatBilling.Application.Features.Documents;

public static class NoteReasons
{
    // Catalog 09: corrects the pending amount and the installments of a credit invoice, the note amounts are zero
    public const string InstallmentCorrection = "13";

    public static bool CorrectsInstallments(NoteRequest request) =>
        request is IssueCreditNoteCommand && request.ReasonCode == InstallmentCorrection;
}
