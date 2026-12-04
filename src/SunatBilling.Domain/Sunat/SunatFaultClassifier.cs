using System.Globalization;

namespace SunatBilling.Domain.Sunat;

// Only source of truth for the meaning of SUNAT response codes
public static class SunatFaultClassifier
{
    public static SunatOutcome Classify(string? code)
    {
        if (!int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            return SunatOutcome.Unknown;
        }

        return value switch
        {
            0 => SunatOutcome.Accepted,
            100 or 109 or 200 or (>= 130 and <= 138) => SunatOutcome.Retry,
            (>= 101 and <= 113) or 154 => SunatOutcome.Credentials,
            1032 or 1033 or 2223 or 2324 or 4000 => SunatOutcome.AlreadyRegistered,
            >= 100 and <= 1999 => SunatOutcome.Content,
            >= 2000 and <= 3999 => SunatOutcome.Rejected,
            >= 4001 => SunatOutcome.Accepted,
            _ => SunatOutcome.Unknown
        };
    }
}
