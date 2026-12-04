using System.Text.Json.Serialization;
using Azure.Identity;
using Microsoft.AspNetCore.Mvc;
using SunatBilling.Application;
using SunatBilling.Infrastructure;
using SunatBilling.WebApi.Authentication;
using SunatBilling.WebApi.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Secrets such as the master key come from Key Vault when configured, "--" maps to ":"
if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } vault)
{
    builder.Configuration.AddAzureKeyVault(new Uri(vault), new DefaultAzureCredential());
}

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 512 * 1024;
});

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.AddApiAuthentication();
builder.Services.AddApiRateLimiting(builder.Configuration);
builder.Services.AddApiDocumentation();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddControllers(options => options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
    .AddJsonOptions(options => options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context =>
        new BadRequestObjectResult(Problems.Create(
            context.HttpContext, StatusCodes.Status400BadRequest, "Request.Invalid", "The request body could not be read."))
        {
            ContentTypes = { "application/problem+json" }
        });

builder.AddApiForwardedHeaders();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseMiddleware<AuthFailureThrottle>();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapHealth();

await app.RunAsync();

// Exposed for integration tests
public partial class Program
{
    protected Program()
    {
    }
}
