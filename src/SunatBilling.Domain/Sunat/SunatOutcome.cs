namespace SunatBilling.Domain.Sunat;

public enum SunatOutcome
{
    Accepted,
    Rejected,
    Retry,
    Credentials,
    Content,
    AlreadyRegistered,
    Unknown
}
