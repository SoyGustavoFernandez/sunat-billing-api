namespace SunatBilling.Application.Abstractions;

public interface IDatabaseErrorInspector
{
    // Returns the violated unique index name, or null when the exception is something else
    string? UniqueViolation(Exception exception);

    // Types, codes and constraint names only, never messages: they may carry stored values
    string Describe(Exception exception);
}
