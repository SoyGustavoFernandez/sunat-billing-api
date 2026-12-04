using FluentValidation;
using FluentValidation.Internal;

namespace SunatBilling.Application.Common;

public static class RuleBuilderExtensions
{
    // WithErrorCode only names the last validator of a chain, so the others would answer with a FluentValidation name
    public static IRuleBuilderOptions<T, TProperty> WithErrorCodeForChain<T, TProperty>(this IRuleBuilderOptions<T, TProperty> rule, string code) =>
        rule.Configure(configured =>
        {
            foreach (var component in configured.Components.Cast<RuleComponent<T, TProperty>>())
            {
                component.ErrorCode = code;
            }
        });
}
