namespace SunatBilling.Application.Abstractions;

public sealed record SignedXmlResult(byte[] Content, string DigestValue);
