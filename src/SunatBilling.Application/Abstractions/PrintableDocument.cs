namespace SunatBilling.Application.Abstractions;

// A non null status mark means the printout must not pass as a valid document
public sealed record PrintableDocument(
    DocumentContent Content,
    Issuer Issuer,
    string DigestValue,
    string QrContent,
    string? StatusMark = null,
    bool IsTestEnvironment = false,
    string StatusDetail = "SIN VALIDEZ TRIBUTARIA",
    string? ConsultationUrl = null);
