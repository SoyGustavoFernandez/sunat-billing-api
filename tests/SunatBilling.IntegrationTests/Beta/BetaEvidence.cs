using System.Text.Json.Nodes;

namespace SunatBilling.IntegrationTests.Beta;

public sealed record BetaEvidence(
    string Title,
    JsonNode Document,
    string FullNumber,
    string Status,
    string? ResponseCode,
    string? Description,
    string Notes,
    string DigestValue,
    byte[] SignedXml,
    byte[]? CdrZip,
    DateTimeOffset SentAt,
    string FileStem,
    string? Ticket = null);
