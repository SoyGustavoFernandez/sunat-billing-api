namespace SunatBilling.Domain.Documents;

public sealed record Customer(string DocumentType, string DocumentNumber, string Name, string? Address);
