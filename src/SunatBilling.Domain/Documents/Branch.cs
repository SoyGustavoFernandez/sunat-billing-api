namespace SunatBilling.Domain.Documents;

// Point of sale printed on the document, it is not part of the XML
public sealed record Branch(string Name, string? Address);
