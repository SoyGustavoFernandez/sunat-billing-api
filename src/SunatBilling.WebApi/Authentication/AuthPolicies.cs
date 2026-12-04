namespace SunatBilling.WebApi.Authentication;

public static class AuthPolicies
{
    public const string Platform = "Platform";

    // Operations that manage keys do not accept a JWT
    public const string ApiKeyOnly = "ApiKeyOnly";
}
