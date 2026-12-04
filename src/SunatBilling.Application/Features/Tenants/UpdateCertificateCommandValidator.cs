using FluentValidation;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Tenants;

public sealed class UpdateCertificateCommandValidator : AbstractValidator<UpdateCertificateCommand>
{
    public UpdateCertificateCommandValidator()
    {
        RuleFor(x => x.PfxBase64).NotEmpty().WithErrorCode("Tenant.Certificate.Invalid");
        RuleFor(x => x.Password).NotNull().MaximumLength(100).WithErrorCodeForChain("Tenant.Certificate.WrongPassword");
    }
}
