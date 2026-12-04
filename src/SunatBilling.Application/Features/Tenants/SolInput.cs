namespace SunatBilling.Application.Features.Tenants;

public sealed record SolInput(string User, string Password)
{
    public override string ToString() => "SolInput { *** }";
}
