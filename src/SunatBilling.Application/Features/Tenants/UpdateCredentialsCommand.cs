namespace SunatBilling.Application.Features.Tenants;

public sealed record UpdateCredentialsCommand(string User, string Password) : IRequest<Result>
{
    public override string ToString() => "UpdateCredentialsCommand { *** }";
}
