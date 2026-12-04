namespace SunatBilling.Infrastructure.Sunat;

public static class SunatHttpClients
{
    // No automatic retries: sendBill and sendSummary are repeated only by the queue
    public const string Submit = "sunat-submit";

    // Read only operations, safe to retry
    public const string Query = "sunat-query";
}
