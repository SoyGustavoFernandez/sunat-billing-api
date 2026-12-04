namespace SunatBilling.Application.Common;

public static class LimaClock
{
    // Peru has no daylight saving time
    private static readonly TimeSpan Offset = TimeSpan.FromHours(-5);

    public static DateTime UtcNow(this TimeProvider time) => time.GetUtcNow().UtcDateTime;

    public static DateTime LimaNow(this TimeProvider time) => time.UtcNow().Add(Offset);

    public static DateOnly LimaToday(this TimeProvider time) => DateOnly.FromDateTime(time.LimaNow());

    public static DateOnly ToLimaDate(DateTime utc) => DateOnly.FromDateTime(utc.Add(Offset));
}
