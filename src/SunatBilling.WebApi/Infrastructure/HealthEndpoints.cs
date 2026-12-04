using SunatBilling.Application.Abstractions;
using SunatBilling.Infrastructure.Persistence;

namespace SunatBilling.WebApi.Infrastructure;

public static class HealthEndpoints
{
    // SUNAT is deliberately not checked: its outages must not take instances out
    public static void MapHealth(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }))
            .AllowAnonymous().WithTags("Health").Produces(StatusCodes.Status200OK);
        app.MapGet("/health/ready", async (AppDbContext db, ISecretProtector protector, CancellationToken cancellationToken) =>
        {
            var ready = protector.ActiveKeyId.Length > 0 && await db.Database.CanConnectAsync(cancellationToken);
            return ready
                ? Results.Ok(new { status = "Healthy" })
                : Results.Json(new { status = "Unhealthy" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }).AllowAnonymous().WithTags("Health").Produces(StatusCodes.Status200OK).Produces(StatusCodes.Status503ServiceUnavailable);
    }
}
