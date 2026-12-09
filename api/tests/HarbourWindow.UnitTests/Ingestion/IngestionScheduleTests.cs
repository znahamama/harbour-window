using HarbourWindow.Api.Ingestion;

namespace HarbourWindow.UnitTests.Ingestion;

public sealed class IngestionScheduleTests
{
    private static readonly TimeSpan Quarter = TimeSpan.FromMinutes(15);

    [Theory]
    [InlineData("2026-12-09T12:07:31Z", "2026-12-09T12:15:00Z")]
    [InlineData("2026-12-09T12:15:00Z", "2026-12-09T12:30:00Z")] // exactly on a tick: the next one
    [InlineData("2026-12-09T12:44:59.999Z", "2026-12-09T12:45:00Z")]
    [InlineData("2026-12-09T23:50:00Z", "2026-12-10T00:00:00Z")]
    [InlineData("2026-12-09T09:20:00-03:30", "2026-12-09T13:00:00Z")] // Newfoundland time: 12:50 UTC
    public void Ticks_fall_on_the_quarter_hour_in_utc(string now, string expected)
    {
        var next = IngestionSchedule.NextTick(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), Quarter);

        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), next);
        Assert.Equal(TimeSpan.Zero, next.Offset);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)] // 7 minutes does not divide a day
    public void An_interval_that_does_not_divide_a_day_is_rejected(int minutes)
        => Assert.Throws<ArgumentOutOfRangeException>(
            () => IngestionSchedule.NextTick(DateTimeOffset.UnixEpoch, TimeSpan.FromMinutes(minutes)));
}
