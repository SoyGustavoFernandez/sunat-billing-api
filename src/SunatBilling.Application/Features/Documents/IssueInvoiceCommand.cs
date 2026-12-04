using System.Text.Json.Serialization;

namespace SunatBilling.Application.Features.Documents;

public sealed record IssueInvoiceCommand : IRequest<Result<IssueDocumentResult>>
{
    public string ExternalId { get; init; } = string.Empty;
    public string DocumentType { get; init; } = string.Empty;
    public string Series { get; init; } = string.Empty;
    public int? Number { get; init; }
    public DateOnly IssueDate { get; init; }
    public TimeOnly? IssueTime { get; init; }
    public string? Currency { get; init; }
    public string? EstablishmentCode { get; init; }
    public bool? PricesIncludeIgv { get; init; }
    public CustomerRequest? Customer { get; init; }
    public PaymentTermsRequest? PaymentTerms { get; init; }
    public IReadOnlyList<LineRequest>? Lines { get; init; }

    // Soles per unit of a foreign currency, only used to apply the anonymous receipt limit
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ExchangeRate { get; init; }

    // Printed only, left out of the request hash when absent so older documents still replay
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BranchRequest? Branch { get; init; }
}
