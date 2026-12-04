namespace SunatBilling.Application.Abstractions;

public interface ISunatSoapClient
{
    bool CanQueryCdr { get; }
    Task<SunatReply> SendBillAsync(SolCredentials credentials, string zipName, byte[] zip, CancellationToken cancellationToken);
    Task<SunatReply> SendSummaryAsync(SolCredentials credentials, string zipName, byte[] zip, CancellationToken cancellationToken);
    Task<SunatReply> GetStatusAsync(SolCredentials credentials, string ticket, CancellationToken cancellationToken);

    Task<SunatReply> GetStatusCdrAsync(
        SolCredentials credentials, string ruc, string documentType, string series, int number, CancellationToken cancellationToken);
}
