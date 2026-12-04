using System.Text;
using Dapper;
using Microsoft.Data.SqlClient;
using SunatBilling.Infrastructure.Persistence;

namespace SunatBilling.Infrastructure.Webhooks;

// At least once delivery of the outbox, cross tenant by design
public sealed class WebhookDispatcher(SqlOptions sql, ISecretProtector protector, IHttpClientFactory clients, TimeProvider time)
{
    public const string ClientName = "webhooks";

    private static readonly TimeSpan[] Delays =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(2), TimeSpan.FromHours(12), TimeSpan.FromHours(24)
    ];

    private const string ClaimSql = """
        DECLARE @Claimed TABLE (Id uniqueidentifier);
        UPDATE TOP (1) d
        SET LockedUntil = DATEADD(SECOND, 60, SYSUTCDATETIME()), AttemptCount = AttemptCount + 1
        OUTPUT inserted.Id INTO @Claimed
        FROM dbo.WebhookDeliveries d WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE d.Status = 'Pending' AND d.NextAttemptAt <= SYSUTCDATETIME()
          AND (d.LockedUntil IS NULL OR d.LockedUntil < SYSUTCDATETIME());
        SELECT d.Id, d.TenantId, d.Payload, d.AttemptCount, e.Url, e.IsActive, e.SecretCipher, e.Nonce, e.Tag, e.KeyId
        FROM @Claimed c
        INNER JOIN dbo.WebhookDeliveries d ON d.Id = c.Id
        INNER JOIN dbo.WebhookEndpoints e ON e.TenantId = d.TenantId AND e.Id = d.EndpointId;
        """;

    private const string CompleteSql = """
        UPDATE dbo.WebhookDeliveries
        SET Status = @Status, NextAttemptAt = @NextAttemptAt, LockedUntil = NULL, LastHttpStatus = @HttpStatus,
            LastError = @Error, DeliveredAt = @DeliveredAt
        WHERE Id = @Id AND TenantId = @TenantId;
        """;

    // Returns false when there was nothing to deliver
    public async Task<bool> DispatchNextAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(sql.ConnectionString);
        var delivery = await connection.QuerySingleOrDefaultAsync<PendingDelivery>(
            new CommandDefinition(ClaimSql, cancellationToken: cancellationToken));
        if (delivery is null)
        {
            return false;
        }

        var (httpStatus, error) = delivery.IsActive
            ? await SendAsync(delivery, cancellationToken)
            : (null, "The endpoint was removed.");
        var delivered = error is null;
        var exhausted = !delivery.IsActive || delivery.AttemptCount > Delays.Length;
        var now = time.GetUtcNow().UtcDateTime;
        var undelivered = exhausted ? WebhookDeliveryStatus.Failed : WebhookDeliveryStatus.Pending;
        var status = delivered ? WebhookDeliveryStatus.Delivered : undelivered;

        await connection.ExecuteAsync(new CommandDefinition(
            CompleteSql,
            new
            {
                delivery.Id,
                delivery.TenantId,
                Status = status.ToString(),
                NextAttemptAt = status == WebhookDeliveryStatus.Pending ? now.Add(Delays[delivery.AttemptCount - 1]) : (DateTime?)null,
                HttpStatus = httpStatus,
                Error = error,
                DeliveredAt = delivered ? now : (DateTime?)null
            },
            cancellationToken: cancellationToken));
        return true;
    }

    private async Task<(int? HttpStatus, string? Error)> SendAsync(PendingDelivery delivery, CancellationToken cancellationToken)
    {
        try
        {
            var secret = protector.Unprotect(
                new ProtectedSecret(delivery.SecretCipher, delivery.Nonce, delivery.Tag, delivery.KeyId),
                delivery.TenantId,
                SecretPurpose.WebhookSecret);
            using var request = new HttpRequestMessage(HttpMethod.Post, delivery.Url)
            {
                Content = new StringContent(delivery.Payload, Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-Webhook-Id", delivery.Id.ToString());
            request.Headers.Add("X-Webhook-Signature", WebhookSignature.Create(secret, time.GetUtcNow().ToUnixTimeSeconds(), delivery.Payload));

            using var client = clients.CreateClient(ClientName);

            // The response body is never read
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var status = (int)response.StatusCode;
            return (status, response.IsSuccessStatusCode ? null : $"HTTP {status}");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or UriFormatException or System.Security.Cryptography.CryptographicException)
        {
            return (null, ex.GetType().Name);
        }
    }
}
