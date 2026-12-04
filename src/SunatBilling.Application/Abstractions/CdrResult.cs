namespace SunatBilling.Application.Abstractions;

public sealed record CdrResult(string ResponseCode, string Description, string? ReferenceId, IReadOnlyList<string> Notes);
