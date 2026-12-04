using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace SunatBilling.Infrastructure.Persistence;

public sealed partial class DatabaseErrorInspector : IDatabaseErrorInspector
{
    public string? UniqueViolation(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: 2601 or 2627 } sql)
            {
                var match = IndexName().Match(sql.Message);
                return match.Success ? match.Value : string.Empty;
            }
        }

        return null;
    }

    public string Describe(Exception exception)
    {
        var parts = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            parts.Add(current is SqlException sql ? DescribeSql(sql) : current.GetType().Name);
        }

        return string.Join(" > ", parts);
    }

    private static string DescribeSql(SqlException sql)
    {
        var constraint = ConstraintName().Match(sql.Message);
        var code = sql.Number.ToString(CultureInfo.InvariantCulture);
        return constraint.Success ? $"SqlException({code}, {constraint.Value})" : $"SqlException({code})";
    }

    [GeneratedRegex("(UX|PK)_[A-Za-z0-9_]+", RegexOptions.None, 1000)]
    private static partial Regex IndexName();

    [GeneratedRegex(@"\b(UX|PK|FK|CK|IX|DF)_[A-Za-z0-9_]+", RegexOptions.None, 1000)]
    private static partial Regex ConstraintName();
}
