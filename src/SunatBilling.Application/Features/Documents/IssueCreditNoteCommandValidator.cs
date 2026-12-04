using FluentValidation;

namespace SunatBilling.Application.Features.Documents;

public sealed class IssueCreditNoteCommandValidator : AbstractValidator<IssueCreditNoteCommand>
{
    // Catalog 09 without global discount, export and IVAP
    private static readonly HashSet<string> ReasonCodes =
        ["01", "02", "03", "05", "06", "07", "08", "09", "10", NoteReasons.InstallmentCorrection];

    public IssueCreditNoteCommandValidator() => NoteRequestRules.Apply(this, ReasonCodes);
}
