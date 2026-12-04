namespace SunatBilling.Domain.Documents;

// Point of sale printed on the document, its establishment code lives in DocumentContent and goes to the XML
public sealed record Branch(string Name, string? Address);
