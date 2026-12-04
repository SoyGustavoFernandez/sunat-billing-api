using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Services;

// Outbox: rows are saved by the same SaveChanges as the state change
public class WebhookPublisher(IApplicationDbContext db, TimeProvider time)
{
    public async Task PublishAsync(string eventType, object data, CancellationToken cancellationToken)
    {
        var endpoints = await db.WebhookEndpoints.AsNoTracking().Where(e => e.IsActive).ToListAsync(cancellationToken);
        var now = time.UtcNow();
        foreach (var endpoint in endpoints.Where(e => e.EventsCsv.Split(',').Contains(eventType)))
        {
            var id = Guid.CreateVersion7();
            db.WebhookDeliveries.Add(new WebhookDelivery
            {
                Id = id,
                TenantId = endpoint.TenantId,
                EndpointId = endpoint.Id,
                EventType = eventType,
                Payload = Json.Serialize(new { eventId = id, eventType, occurredAt = now, data }),
                NextAttemptAt = now,
                CreatedAt = now
            });
        }
    }
}
