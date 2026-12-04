namespace SunatBilling.Application.Abstractions;

public sealed record IssuedToken(string AccessToken, string TokenType, int ExpiresIn);
