using System.Security.Cryptography;

namespace SunatBilling.Application.Services;

public static class RetrySchedule
{
    private static readonly int[] Submission = [30, 120, 300, 900, 1800, 3600, 7200];
    private static readonly int[] Ticket = [5, 15, 30, 60, 300, 900];

    public static TimeSpan ForSubmission(int attempt) => Delay(Submission, attempt);

    public static TimeSpan ForTicket(int attempt) => Delay(Ticket, attempt);

    // Last step repeats, with 20 percent jitter
    private static TimeSpan Delay(int[] steps, int attempt)
    {
        var seconds = steps[Math.Clamp(attempt - 1, 0, steps.Length - 1)];
        var jitter = RandomNumberGenerator.GetInt32(80, 121) / 100.0;
        return TimeSpan.FromSeconds(seconds * jitter);
    }
}
