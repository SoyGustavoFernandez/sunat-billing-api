using FluentValidation;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Tenants;

public sealed class UpdateCredentialsCommandValidator : AbstractValidator<UpdateCredentialsCommand>
{
    public UpdateCredentialsCommandValidator()
    {
        RuleFor(x => x.User).NotEmpty().MaximumLength(20).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Tenant.Sol.User.Invalid");
        RuleFor(x => x.Password).NotEmpty().MaximumLength(100).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Tenant.Sol.Password.Invalid");
    }
}
