namespace SunatBilling.Application.Features.Documents;

public sealed record SunatDto(string? ResponseCode, string? Description, IReadOnlyList<string> Notes);
