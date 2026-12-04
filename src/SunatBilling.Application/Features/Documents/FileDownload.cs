namespace SunatBilling.Application.Features.Documents;

public sealed record FileDownload(string FileName, string ContentType, byte[] Content);
