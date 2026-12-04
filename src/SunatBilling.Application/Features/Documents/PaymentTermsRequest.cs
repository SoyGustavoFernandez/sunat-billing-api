namespace SunatBilling.Application.Features.Documents;

public sealed record PaymentTermsRequest(string Type, IReadOnlyList<InstallmentRequest>? Installments);
