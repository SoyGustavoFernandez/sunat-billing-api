namespace SunatBilling.Application.Common;

// Single rule for the consultation address printed on the PDF, whether it comes from a tenant or from configuration
public static class ConsultationUrlRule
{
    public const int MaxLength = 200;

    // Printable ASCII only, so no space, line break, control or look alike character reaches the printout
    public static bool IsValid(string value, bool allowHttp) =>
        value.Length <= MaxLength
        && value.All(c => c is > ' ' and <= '~' and not '\\')
        && Uri.TryCreate(value, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttps || (allowHttp && url.Scheme == Uri.UriSchemeHttp))
        && value.StartsWith(url.Scheme + "://", StringComparison.OrdinalIgnoreCase)
        && url.Host.Length > 0
        && !value[(url.Scheme.Length + 3)..].Split('/', '?', '#')[0].Contains('@');
}
