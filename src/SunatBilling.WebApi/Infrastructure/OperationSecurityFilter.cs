using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using SunatBilling.WebApi.Authentication;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace SunatBilling.WebApi.Infrastructure;

// Each operation declares only the credentials it really accepts
public sealed class OperationSecurityFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any())
        {
            operation.Security = [];
            return;
        }

        string[] schemes = metadata.OfType<IAuthorizeData>().Select(a => a.Policy).FirstOrDefault(p => p is not null) switch
        {
            AuthPolicies.Platform => [AuthSchemes.PlatformKey],
            AuthPolicies.ApiKeyOnly => [AuthSchemes.ApiKey],
            _ => [AuthSchemes.ApiKey, AuthSchemes.Bearer]
        };
        operation.Security = schemes
            .Select(s => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(s, context.Document)] = [] })
            .ToList();
    }
}
