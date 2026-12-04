namespace SunatBilling.Application.Options;

// Set from the host environment, never from configuration
public sealed class ConsultationUrlOptions
{
    // Plain http only in Development, QA and Production require https
    public bool AllowHttp { get; set; }
}
