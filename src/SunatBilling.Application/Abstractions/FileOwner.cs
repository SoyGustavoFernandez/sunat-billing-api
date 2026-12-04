namespace SunatBilling.Application.Abstractions;

public sealed record FileOwner(Guid? DocumentId, Guid? VoidBatchId)
{
    public static FileOwner Document(Guid id) => new(id, null);
    public static FileOwner Batch(Guid id) => new(null, id);
}
