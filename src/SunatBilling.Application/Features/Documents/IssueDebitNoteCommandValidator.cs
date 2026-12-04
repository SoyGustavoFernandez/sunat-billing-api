using FluentValidation;

namespace SunatBilling.Application.Features.Documents;

public sealed class IssueDebitNoteCommandValidator : AbstractValidator<IssueDebitNoteCommand>
{
    // Catalog 10
    private static readonly HashSet<string> ReasonCodes = ["01", "02", "03"];

    public IssueDebitNoteCommandValidator() => NoteRequestRules.Apply(this, ReasonCodes);
}
