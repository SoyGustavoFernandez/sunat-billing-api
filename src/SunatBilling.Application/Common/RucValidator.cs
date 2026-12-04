namespace SunatBilling.Application.Common;

public static class RucValidator
{
    private static readonly int[] Weights = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];

    // Eleven digits with the official modulo 11 check digit
    public static bool IsValid(string? ruc)
    {
        if (ruc is not { Length: 11 } || !ruc.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = Weights.Select((weight, i) => (ruc[i] - '0') * weight).Sum();
        var check = (11 - (sum % 11)) % 10;
        return ruc[10] - '0' == check;
    }
}
