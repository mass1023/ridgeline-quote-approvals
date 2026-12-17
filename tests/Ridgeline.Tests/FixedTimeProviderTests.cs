using Ridgeline.Api.Infrastructure;

namespace Ridgeline.Tests;

public class FixedTimeProviderTests
{
    [Fact]
    public void Local_now_keeps_the_configured_date_and_offset()
    {
        // 23:30 Central is already the next day in UTC.
        var now = DateTimeOffset.Parse("2026-10-12T23:30:00-05:00");

        var local = new FixedTimeProvider(now).GetLocalNow();

        Assert.True(now.EqualsExact(local));
    }
}
