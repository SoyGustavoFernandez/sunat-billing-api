namespace SunatBilling.Domain.Common;

public static class Money
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal RoundUnit(decimal value) => Math.Round(value, 10, MidpointRounding.AwayFromZero);
}
