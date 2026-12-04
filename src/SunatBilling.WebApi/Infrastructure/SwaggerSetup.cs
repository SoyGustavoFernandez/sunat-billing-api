using Microsoft.OpenApi;
using SunatBilling.WebApi.Authentication;

namespace SunatBilling.WebApi.Infrastructure;

public static class SwaggerSetup
{
    public static IServiceCollection AddApiDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "SUNAT Billing API",
                Version = "v1",
                Description = "Multi tenant electronic invoicing (SEE - Del Contribuyente), SUNAT Beta."
            });
            options.AddSecurityDefinition(AuthSchemes.ApiKey, Header(AuthSchemes.ApiKeyHeader));
            options.AddSecurityDefinition(AuthSchemes.PlatformKey, Header(AuthSchemes.PlatformKeyHeader));
            options.AddSecurityDefinition(AuthSchemes.Bearer, new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });
            options.OperationFilter<OperationSecurityFilter>();
            options.OperationFilter<OperationExamplesFilter>();

            var xml = Path.Combine(AppContext.BaseDirectory, "SunatBilling.WebApi.xml");
            if (File.Exists(xml))
            {
                options.IncludeXmlComments(xml);
            }
        });
        return services;
    }

    private static OpenApiSecurityScheme Header(string name) =>
        new() { Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Header, Name = name };
}
