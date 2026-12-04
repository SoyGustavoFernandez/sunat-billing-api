using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Auth;

public sealed record IssueTokenCommand(Guid ApiKeyId) : IRequest<Result<IssuedToken>>;
