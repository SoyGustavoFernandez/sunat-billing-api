namespace SunatBilling.Application.Abstractions;

// SUNAT answers never surface as exceptions
public sealed record SunatReply(SunatReplyKind Kind)
{
    public byte[]? CdrZip { get; init; }
    public string? Ticket { get; init; }
    public string? Code { get; init; }
    public string? Message { get; init; }
    public int? HttpStatus { get; init; }

    // False when the request provably never left, e.g. the circuit is open
    public bool MayHaveReachedSunat { get; init; } = true;

    public static SunatReply Cdr(byte[] zip, string? statusCode = null) => new(SunatReplyKind.Cdr) { CdrZip = zip, Code = statusCode, HttpStatus = 200 };
    public static SunatReply TicketIssued(string ticket) => new(SunatReplyKind.Ticket) { Ticket = ticket, HttpStatus = 200 };
    public static SunatReply Processing() => new(SunatReplyKind.Processing) { Code = "98", HttpStatus = 200 };

    public static SunatReply Fault(string code, string message, int? httpStatus = null) =>
        new(SunatReplyKind.Fault) { Code = code, Message = message, HttpStatus = httpStatus };

    public static SunatReply Unreachable(string reason, int? httpStatus = null, bool mayHaveReachedSunat = true) =>
        new(SunatReplyKind.Unreachable) { Message = reason, HttpStatus = httpStatus, MayHaveReachedSunat = mayHaveReachedSunat };
}
