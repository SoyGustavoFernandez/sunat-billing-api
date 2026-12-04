namespace SunatBilling.Application.Features.Documents;

public sealed record InstallmentRequest(decimal Amount, DateOnly DueDate);
