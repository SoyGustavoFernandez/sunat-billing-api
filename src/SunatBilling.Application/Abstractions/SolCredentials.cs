namespace SunatBilling.Application.Abstractions;

// Username is the RUC followed by the SOL user
public sealed record SolCredentials(string Username, string Password)
{
    public override string ToString() => "SolCredentials { *** }";
}
