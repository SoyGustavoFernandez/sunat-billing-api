namespace SunatBilling.Application.Features.Tenants;

public sealed record CertificateResponse(string Thumbprint, string Subject, DateTime NotAfter);
