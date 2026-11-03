using Microsoft.Extensions.Logging.Abstractions;
using Pms.Domain.Enums;
using Pms.Infrastructure.Attendance;
using Pms.Infrastructure.Persistence;
using Pms.Tests.Support;

namespace Pms.Tests.Attendance;

/// <summary>The shared test world plus an AttendanceService wired to it.</summary>
public abstract class AttendanceTestBase : TestWorld
{
    protected readonly AttendanceService Service;

    protected AttendanceTestBase() => Service = NewService();

    protected AttendanceService NewService() => new(Db, Caller, new WorkSettingsProvider(Db), new NotificationPublisher(Db),
        Clock, NullLogger<AttendanceService>.Instance);

    /// <summary>The usual full day: in 9:30, lunch 45 min, tea 15 min, out 6:30 PM = 8h 00m worked.</summary>
    protected async Task WorkAFullDayAsync()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 12, 0);
        await Service.StartBreakAsync(BreakType.Lunch);
        Clock.SetIst(2026, 11, 3, 12, 45);
        await Service.EndBreakAsync();
        Clock.SetIst(2026, 11, 3, 16, 0);
        await Service.StartBreakAsync(BreakType.Tea);
        Clock.SetIst(2026, 11, 3, 16, 15);
        await Service.EndBreakAsync();
        Clock.SetIst(2026, 11, 3, 18, 30);
        await Service.CheckOutAsync(false);
    }
}
