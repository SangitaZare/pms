using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Calendar;
using Pms.Domain.Enums;
using Pms.Infrastructure.Calendar;
using Pms.Infrastructure.Persistence;
using Pms.Tests.Support;

namespace Pms.Tests.Calendar;

/// <summary>The shared test world plus a CalendarService wired to it. Today is Tuesday 3 Nov 2026.</summary>
public abstract class CalendarTestBase : TestWorld
{
    protected readonly CalendarService Service;

    protected CalendarTestBase() => Service = new CalendarService(Db, Caller, new NotificationPublisher(Db), Clock, NullLogger<CalendarService>.Instance);

    protected static CalendarQuery November => new(D(1), D(30));

    protected static SaveCalendarEventRequest Holiday(string title, int day, int? endDay = null, int month = 11) =>
        new(title, CalendarEventType.Holiday, D(day, month), D(endDay ?? day, month), null);

    protected static SaveCalendarEventRequest Event(string title, int day, int? endDay = null, int month = 11) =>
        new(title, CalendarEventType.Event, D(day, month), D(endDay ?? day, month), null);

    protected Pms.Domain.Entities.Employee WithBirthday(Pms.Domain.Entities.Employee e, DateOnly dateOfBirth, DateOnly? joined = null)
    {
        e.DateOfBirth = dateOfBirth;
        if (joined is not null) e.DateOfJoining = joined.Value;
        Db.SaveChanges();
        return e;
    }
}
