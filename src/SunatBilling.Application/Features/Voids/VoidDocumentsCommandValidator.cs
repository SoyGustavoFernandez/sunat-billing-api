using FluentValidation;

using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Voids;

public sealed class VoidDocumentsCommandValidator : AbstractValidator<VoidDocumentsCommand>
{
    public VoidDocumentsCommandValidator()
    {
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64).Matches(@"^[\x20-\x7E]+\z").WithErrorCodeForChain("Void.ExternalId.Invalid");
        RuleFor(x => x.Documents).NotEmpty().WithErrorCode("Void.Documents.Empty");
        RuleFor(x => x.Documents)
            .Must(d => d is null || (d.Count <= 100 && d.All(i => i is not null) && d.Select(i => i.DocumentId).Distinct().Count() == d.Count))
            .WithErrorCode("Void.Documents.Invalid");
        RuleForEach(x => x.Documents)
            .Must(i => i is not null && !string.IsNullOrWhiteSpace(i.Reason) && i.Reason.Trim().Length >= 3 && i.Reason.Length <= 100 && XmlText.IsSingleLine(i.Reason))
            .WithErrorCode("Void.Reason.Invalid");
    }
}
