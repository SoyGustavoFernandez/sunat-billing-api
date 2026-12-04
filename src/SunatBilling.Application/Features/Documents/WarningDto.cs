namespace SunatBilling.Application.Features.Documents;

// Advice of this API about an accepted request, unrelated to the observations of SUNAT
public sealed record WarningDto(string Code, string Message);
