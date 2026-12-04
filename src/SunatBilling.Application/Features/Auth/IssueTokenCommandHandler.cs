using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Features.Auth;

public sealed class IssueTokenCommandHandler(ITenantContext tenantContext, ITokenIssuer tokens)
    : IRequestHandler<IssueTokenCommand, Result<IssuedToken>>
{
    public Task<Result<IssuedToken>> Handle(IssueTokenCommand request, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(tokens.Issue(tenantContext.TenantId, request.ApiKeyId)));
}
