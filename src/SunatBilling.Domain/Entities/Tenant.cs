namespace SunatBilling.Domain.Entities;

public sealed class Tenant
{
    public Guid Id { get; set; }
    public required string Ruc { get; set; }
    public required string LegalName { get; set; }
    public string? TradeName { get; set; }
    public required string Ubigeo { get; set; }
    public required string Department { get; set; }
    public required string Province { get; set; }
    public required string District { get; set; }
    public string? Urbanization { get; set; }
    public required string AddressLine { get; set; }
    public string EstablishmentCode { get; set; } = "0000";

    // Page where the buyer looks the document up, printed on the PDF
    public string? ConsultationUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
