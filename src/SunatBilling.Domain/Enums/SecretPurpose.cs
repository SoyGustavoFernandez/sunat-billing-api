namespace SunatBilling.Domain.Enums;

// Part of the AES-GCM associated data
public enum SecretPurpose
{
    SolPassword,
    CertificatePfx,
    CertificatePassword,
    WebhookSecret
}
