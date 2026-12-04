namespace SunatBilling.Application.Features.Documents;

public sealed record CustomerRequest(string DocumentType, string DocumentNumber, string Name, string? Address);
