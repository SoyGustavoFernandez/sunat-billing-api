using FluentValidation;
using Microsoft.Extensions.Options;
using SunatBilling.Application.Common;
using SunatBilling.Application.Options;

namespace SunatBilling.Application.Features.Tenants;

public sealed class UpdateConsultationUrlCommandValidator : AbstractValidator<UpdateConsultationUrlCommand>
{
    public UpdateConsultationUrlCommandValidator(IOptions<ConsultationUrlOptions> options) =>
        RuleFor(x => x.ConsultationUrl)
            .Must(url => url is not null && ConsultationUrlRule.IsValid(url, options.Value.AllowHttp))
            .WithErrorCode("Tenant.ConsultationUrl.Invalid");
}
