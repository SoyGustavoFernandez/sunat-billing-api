namespace SunatBilling.Application.Abstractions;

public sealed record CertificateInfo(string Thumbprint, string Subject, DateTime NotBefore, DateTime NotAfter)
{
    // RUC numbers declared by the certificate subject
    public IReadOnlyList<string> SubjectRucs { get; init; } = [];
}
