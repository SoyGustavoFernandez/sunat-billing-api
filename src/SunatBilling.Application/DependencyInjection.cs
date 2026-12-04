using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SunatBilling.Application.Behaviors;
using SunatBilling.Application.Services;

namespace SunatBilling.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });
        services.AddValidatorsFromAssembly(assembly);
        services.AddScoped<SubmissionProcessor>();
        services.AddScoped<DocumentIssuer>();
        services.AddScoped<Features.Documents.NoteIssuer>();
        services.AddScoped<WebhookPublisher>();
        services.AddScoped<TenantSecrets>();
        return services;
    }
}
