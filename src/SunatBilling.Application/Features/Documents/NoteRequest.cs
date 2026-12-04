using System.Text.Json.Serialization;

namespace SunatBilling.Application.Features.Documents;

// Fields shared by credit and debit notes, currency and customer come from the affected document
public abstract record NoteRequest : IRequest<Result<IssueDocumentResult>>
{
    public string ExternalId { get; init; } = string.Empty;
    public string Series { get; init; } = string.Empty;
    public int? Number { get; init; }
    public DateOnly IssueDate { get; init; }
    public TimeOnly? IssueTime { get; init; }
    public AffectedDocumentRequest? AffectedDocument { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public bool? PricesIncludeIgv { get; init; }
    public IReadOnlyList<LineRequest>? Lines { get; init; }

    // Only for credit note reason 13, left out of the request hash when absent so older notes still replay
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PaymentTermsRequest? PaymentTerms { get; init; }

    // Without it, or without its code, the note keeps those of the affected document
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BranchRequest? Branch { get; init; }
}
