namespace Ridgeline.Api.Infrastructure;

/// <summary>
/// Always returns the same instant. The local time zone takes its offset from that instant, so "today"
/// is the date as written in the setting, whatever time zone the server runs in.
/// </summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();

    public override TimeZoneInfo LocalTimeZone { get; } =
        TimeZoneInfo.CreateCustomTimeZone("Fixed", now.Offset, "Fixed", "Fixed");
}
