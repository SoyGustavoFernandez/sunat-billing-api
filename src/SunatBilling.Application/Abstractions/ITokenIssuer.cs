namespace SunatBilling.Application.Abstractions;

public interface ITokenIssuer
{
    IssuedToken Issue(Guid tenantId, Guid apiKeyId);
}
