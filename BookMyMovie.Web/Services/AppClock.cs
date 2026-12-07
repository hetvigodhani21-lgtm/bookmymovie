namespace BookMyMovie.Web.Services;

/// <summary>
/// The app's notion of "now". All times are stored as India Standard Time wall-clock values
/// (show times are local by nature and the app serves Indian cities only).
/// </summary>
public interface IAppClock
{
    /// <summary>Current IST time, truncated to whole seconds so values round-trip through datetime(6) unchanged.</summary>
    DateTime Now { get; }

    DateTime Today { get; }
}

public sealed class AppClock(TimeProvider timeProvider) : IAppClock
{
    private static readonly TimeZoneInfo IndiaStandardTime = ResolveTimeZone();

    public DateTime Now
    {
        get
        {
            var local = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), IndiaStandardTime).DateTime;
            return new DateTime(local.Ticks - local.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
        }
    }

    public DateTime Today => Now.Date;

    private static TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
        }
    }
}
