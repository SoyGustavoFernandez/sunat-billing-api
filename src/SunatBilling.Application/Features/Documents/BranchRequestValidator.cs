using FluentValidation;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Documents;

public sealed class BranchRequestValidator : AbstractValidator<BranchRequest>
{
    public BranchRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Document.Branch.Name.Invalid");
        RuleFor(x => x.Address).MaximumLength(200).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Document.Branch.Address.Invalid");
        RuleFor(x => x.EstablishmentCode).Matches(@"^[0-9]{4}\z").WithErrorCode("Document.Branch.EstablishmentCode.Invalid");
    }
}
