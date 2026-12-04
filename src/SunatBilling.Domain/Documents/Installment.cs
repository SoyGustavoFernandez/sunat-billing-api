namespace SunatBilling.Domain.Documents;

public sealed record Installment(decimal Amount, DateOnly DueDate);
