using Pms.Domain.Rules;

namespace Pms.Tests.Domain;

public class IstTimeTests
{
    [Fact]
    public void Utc_to_ist_adds_5_30()
    {
        var ist = IstTime.ToIst(new DateTime(2026, 11, 3, 4, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new DateTime(2026, 11, 3, 9, 30, 0), ist);
    }

    [Fact]
    public void Late_evening_utc_is_already_the_next_day_in_ist()
    {
        // 7:00 PM UTC on 3 Nov is 12:30 AM IST on 4 Nov
        var utc = new DateTime(2026, 11, 3, 19, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 11, 4), IstTime.ToIstDate(utc));
    }

    [Fact]
    public void Early_morning_ist_check_in_belongs_to_that_ist_date()
    {
        // 12:30 AM IST on 4 Nov is 7:00 PM UTC on 3 Nov
        var utc = IstTime.ToUtc(new DateOnly(2026, 11, 4), new TimeOnly(0, 30));
        Assert.Equal(new DateTime(2026, 11, 3, 19, 0, 0, DateTimeKind.Utc), utc);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
    }

    [Fact]
    public void Missed_checkout_cutoff_11_59_pm_ist_converts_to_18_29_utc()
    {
        var cutoff = IstTime.ToUtc(new DateOnly(2026, 11, 3), new TimeOnly(23, 59));
        Assert.Equal(new DateTime(2026, 11, 3, 18, 29, 0, DateTimeKind.Utc), cutoff);
    }

    [Fact]
    public void Round_trip_is_stable()
    {
        var utc = new DateTime(2026, 12, 31, 18, 45, 0, DateTimeKind.Utc);
        var ist = IstTime.ToIst(utc);
        Assert.Equal(utc, IstTime.ToUtc(DateOnly.FromDateTime(ist), TimeOnly.FromDateTime(ist)));
    }
}
