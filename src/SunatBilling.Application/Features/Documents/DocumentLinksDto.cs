namespace SunatBilling.Application.Features.Documents;

public sealed record DocumentLinksDto(string Self, string Xml, string? Cdr, string Pdf);
