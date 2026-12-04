using SunatBilling.Domain.Enums;

namespace SunatBilling.Domain.Entities;

// State shared by documents and void batches while they travel to SUNAT
public abstract class SubmissionItem : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public byte[] RequestHash { get; set; } = [];
    public DateOnly IssueDate { get; set; }
    public string? SunatCode { get; protected set; }
    public string? SunatDescription { get; protected set; }
    public string? SunatNotesJson { get; protected set; }
    public ErrorCategory? ErrorCategory { get; protected set; }
    public int AttemptCount { get; set; }
    public DateTime? NextAttemptAt { get; protected set; }
    public Guid? LockId { get; protected set; }
    public DateTime? LockedUntil { get; protected set; }

    // True once an attempt may have reached SUNAT without us knowing the answer
    public bool HasUnknownOutcome { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public void Lock(Guid lockId, DateTime utcNow, TimeSpan lease)
    {
        LockId = lockId;
        LockedUntil = utcNow.Add(lease);
        NextAttemptAt = utcNow;
        AttemptCount++;
    }

    protected void Release(DateTime? nextAttemptAt)
    {
        LockId = null;
        LockedUntil = null;
        NextAttemptAt = nextAttemptAt;
    }

    protected void SetResponse(string? code, string? description, string? notesJson)
    {
        SunatCode = Truncate(code, 10);
        SunatDescription = Truncate(description, 500);
        SunatNotesJson = notesJson;
    }

    protected void ClearError() => ErrorCategory = null;

    protected void SetError(ErrorCategory? category) => ErrorCategory = category;

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}
