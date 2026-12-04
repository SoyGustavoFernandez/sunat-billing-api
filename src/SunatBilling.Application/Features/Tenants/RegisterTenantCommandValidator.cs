using FluentValidation;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Common;
using SunatBilling.Application.Options;

namespace SunatBilling.Application.Features.Tenants;

public sealed class RegisterTenantCommandValidator : AbstractValidator<RegisterTenantCommand>
{
    public RegisterTenantCommandValidator(IOptions<ConsultationUrlOptions> options)
    {
        RuleFor(x => x.ConsultationUrl)
            .Must(url => url is null || ConsultationUrlRule.IsValid(url, options.Value.AllowHttp))
            .WithErrorCode("Tenant.ConsultationUrl.Invalid");
        RuleFor(x => x.Ruc).Must(RucValidator.IsValid).WithErrorCode("Tenant.Ruc.Invalid");
        RuleFor(x => x.LegalName).NotEmpty().MaximumLength(200).Must(XmlText.IsName).WithErrorCodeForChain("Tenant.LegalName.Invalid");
        RuleFor(x => x.TradeName).MaximumLength(200).Must(XmlText.IsName).WithErrorCodeForChain("Tenant.TradeName.Invalid");
        RuleFor(x => x.Address).NotNull().WithErrorCode("Tenant.Address.Required");
        RuleFor(x => x.Sol).NotNull().WithErrorCode("Tenant.Sol.Required");
        RuleFor(x => x.Certificate).NotNull().WithErrorCode("Tenant.Certificate.Invalid");
        When(x => x.Address is not null, () =>
        {
            RuleFor(x => x.Address.Ubigeo).NotNull().Matches(@"^[0-9]{6}\z").WithErrorCodeForChain("Tenant.Address.Ubigeo.Invalid");
            RuleFor(x => x.Address.Department).NotEmpty().MaximumLength(30).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Tenant.Address.Department.Invalid");
            RuleFor(x => x.Address.Province).NotEmpty().MaximumLength(30).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Tenant.Address.Province.Invalid");
            RuleFor(x => x.Address.District).NotEmpty().MaximumLength(30).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Tenant.Address.District.Invalid");
            RuleFor(x => x.Address.Urbanization).MaximumLength(25).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Tenant.Address.Urbanization.Invalid");
            RuleFor(x => x.Address.AddressLine).NotEmpty().MaximumLength(200).Must(XmlText.IsName).WithErrorCodeForChain("Tenant.Address.AddressLine.Invalid");
            RuleFor(x => x.Address.EstablishmentCode).Matches(@"^[0-9]{4}\z").WithErrorCode("Tenant.Address.EstablishmentCode.Invalid");
        });
        When(x => x.Sol is not null, () =>
        {
            RuleFor(x => x.Sol.User).NotEmpty().MaximumLength(20).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Tenant.Sol.User.Invalid");
            RuleFor(x => x.Sol.Password).NotEmpty().MaximumLength(100).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Tenant.Sol.Password.Invalid");
        });
        When(x => x.Certificate is not null, () =>
        {
            RuleFor(x => x.Certificate.PfxBase64).NotEmpty().WithErrorCode("Tenant.Certificate.Invalid");
            RuleFor(x => x.Certificate.Password).NotNull().MaximumLength(100).WithErrorCodeForChain("Tenant.Certificate.WrongPassword");
        });
    }
}
