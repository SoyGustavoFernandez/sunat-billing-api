namespace SunatBilling.Application.Abstractions;

public sealed record WorkItem(WorkItemKind Kind, Guid TenantId, Guid Id, Guid LockId);
