using System.Text.Json.Serialization;

namespace SunatBilling.Application.Features.Documents;

// The code is left out of the request hash when absent so older requests still replay
public sealed record BranchRequest(
    string Name,
    string? Address,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EstablishmentCode = null);
