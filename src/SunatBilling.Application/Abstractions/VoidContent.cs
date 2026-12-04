namespace SunatBilling.Application.Abstractions;

public sealed record VoidContent(VoidBatchKind Kind, string Identifier, DateOnly IssueDate, DateOnly ReferenceDate, IReadOnlyList<VoidLine> Lines);
