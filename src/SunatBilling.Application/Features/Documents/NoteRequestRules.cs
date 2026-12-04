using FluentValidation;

using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Documents;

internal static class NoteRequestRules
{
    public static void Apply<T>(AbstractValidator<T> validator, IReadOnlySet<string> reasonCodes)
        where T : NoteRequest
    {
        validator.RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64).Matches(@"^[\x20-\x7E]+\z").WithErrorCodeForChain("Document.ExternalId.Invalid");
        validator.RuleFor(x => x.AffectedDocument).NotNull().WithErrorCode("Document.Affected.Required");
        validator.RuleFor(x => x.AffectedDocument)
            .Must(a => a is null || a.DocumentType is "01" or "03")
            .WithErrorCode("Document.Affected.Required");
        validator.RuleFor(x => x.Series)
            .Must((c, s) => s is { Length: 4 } && s.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch))
                && s[0] == (c.AffectedDocument?.DocumentType == "03" ? 'B' : 'F'))
            .WithErrorCode("Document.Series.Invalid");
        validator.RuleFor(x => x.Branch!).SetValidator(new BranchRequestValidator()).When(x => x.Branch is not null);
        validator.RuleFor(x => x.Number).InclusiveBetween(1, 99_999_999).WithErrorCode("Document.Number.Invalid");
        validator.RuleFor(x => x.IssueDate).NotEqual(default(DateOnly)).WithErrorCode("Document.IssueDate.Invalid");
        validator.RuleFor(x => x.ReasonCode).Must(c => c is not null && reasonCodes.Contains(c)).WithErrorCode("Document.ReasonCode.Invalid");
        validator.RuleFor(x => x.Reason).NotEmpty().MaximumLength(255).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Document.Reason.Invalid");
        validator.When(NoteReasons.CorrectsInstallments, () => ApplyInstallmentCorrection(validator))
            .Otherwise(() => ApplyAmounts(validator));
    }

    // Reason 13: SUNAT requires a credit invoice, the installments and a zero total (3257, 3315)
    private static void ApplyInstallmentCorrection<T>(AbstractValidator<T> validator)
        where T : NoteRequest
    {
        validator.RuleFor(x => x.AffectedDocument)
            .Must(a => a is null || a.DocumentType == "01")
            .WithErrorCode("Document.Affected.NotInvoice");
        validator.RuleFor(x => x.Lines).Must(l => l is null || l.Count == 0).WithErrorCode("Document.Lines.NotAllowed");
        validator.RuleFor(x => x.PricesIncludeIgv).Null().WithErrorCode("Document.PricesIncludeIgv.NotAllowed");
        validator.RuleFor(x => x.PaymentTerms)
            .Must(p => p is { Type: "credit", Installments.Count: > 0 and <= 36 }
                && p.Installments.All(i => i is not null && i.Amount is > 0 and <= LineRequestValidator.MaxTotal && decimal.Round(i.Amount, 2) == i.Amount))
            .WithErrorCode("Document.PaymentTerms.Invalid");
    }

    private static void ApplyAmounts<T>(AbstractValidator<T> validator)
        where T : NoteRequest
    {
        validator.RuleFor(x => x.PaymentTerms).Null().WithErrorCode("Document.PaymentTerms.NotAllowed");
        validator.RuleFor(x => x.PricesIncludeIgv).NotNull().WithErrorCode("Document.PricesIncludeIgv.Required");
        validator.RuleFor(x => x.Lines).NotEmpty().WithErrorCode("Document.Lines.Empty");
        validator.RuleFor(x => x.Lines).Must(l => l is null || l.Count <= 500).WithErrorCode("Document.Lines.TooMany");
        validator.RuleFor(x => x.Lines).Must(LineRequestValidator.FitsTotals).WithErrorCode("Document.Total.TooLarge");
        validator.RuleForEach(x => x.Lines).NotNull().WithErrorCode("Document.Lines.Empty").SetValidator(new LineRequestValidator());
    }
}
