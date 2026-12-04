namespace SunatBilling.Application.Features.Tenants;

// DaysRemaining counts whole days and is negative once expired
public sealed record CertificateStatusDto(
    string Thumbprint, string Subject, DateTime NotBefore, DateTime NotAfter, int DaysRemaining, bool IsValid);
