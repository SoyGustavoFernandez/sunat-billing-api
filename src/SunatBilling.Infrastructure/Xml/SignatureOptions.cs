namespace SunatBilling.Infrastructure.Xml;

public sealed class SignatureOptions
{
    public const string Section = "Signature";

    // RsaSha256 (default) or RsaSha1
    public string SignatureAlgorithm { get; set; } = "RsaSha256";

    // Sha256 (default) or Sha1
    public string DigestAlgorithm { get; set; } = "Sha256";

    // Exclusive (default) or Inclusive
    public string Canonicalization { get; set; } = "Exclusive";

    public bool IsValid() =>
        SignatureAlgorithm is "RsaSha256" or "RsaSha1"
        && DigestAlgorithm is "Sha256" or "Sha1"
        && Canonicalization is "Exclusive" or "Inclusive";
}
