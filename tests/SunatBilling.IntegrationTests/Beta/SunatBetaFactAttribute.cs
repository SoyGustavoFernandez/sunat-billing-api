namespace SunatBilling.IntegrationTests.Beta;

// Real calls to SUNAT Beta run only when asked for with SUNAT_BETA=1
public sealed class SunatBetaFactAttribute : FactAttribute
{
    public SunatBetaFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SUNAT_BETA") != "1")
        {
            Skip = "Set SUNAT_BETA=1 to call SUNAT Beta.";
        }
    }
}
