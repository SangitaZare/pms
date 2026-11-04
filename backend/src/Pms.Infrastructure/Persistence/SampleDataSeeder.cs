using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pms.Application.Common;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure.Identity;

namespace Pms.Infrastructure.Persistence;

/// <summary>
/// Demo data that matches the approved design mockups: the same people, departments, leave balances and the same
/// kinds of days (a Full Day, a Short Day, a day on leave, a Missed Checkout). Dates are worked out from today so the
/// demo looks right whenever it is run. Development only, and safe to run twice: it does nothing once Rahul exists.
/// </summary>
public static class SampleDataSeeder
{
    private sealed record Person(string Code, string First, string Last, string Department, string Designation, string Role,
        bool Active, DateOnly Born, DateOnly Joined, string Mobile);

    private static readonly Person[] People =
    [
        new("EMP0002", "Priya", "Shah", "Human Resources", "HR Manager", Roles.HR, true, new(1988, 7, 19), new(2020, 3, 2), "9812345670"),
        new("EMP0008", "Divya", "Nair", "Finance", "Finance Analyst", Roles.Employee, true, new(1994, 9, 30), new(2022, 1, 17), "9823456701"),
        new("EMP0014", "Rahul", "Patil", "Engineering", "Software Engineer", Roles.Employee, true, new(1997, 2, 4), new(2023, 6, 12), "9876543210"),
        new("EMP0019", "Mohit", "Rao", "Engineering", "DevOps Engineer", Roles.Employee, false, new(1992, 5, 11), new(2021, 8, 9), "9834567012"),
        new("EMP0021", "Sneha", "Kulkarni", "Sales", "Account Executive", Roles.Employee, true, new(1996, 11, 8), new(2022, 4, 4), "9845670123"),
        new("EMP0032", "Arjun", "Mehta", "Engineering", "QA Engineer", Roles.Employee, true, new(1995, 11, 21), new(2024, 2, 12), "9856701234"),
        new("EMP0040", "Karan", "Shah", "Engineering", "Backend Engineer", Roles.Employee, true, new(1993, 3, 14), new(2023, 9, 4), "9867012345"),
        new("EMP0044", "Anita", "Desai", "Sales", "Sales Executive", Roles.Employee, true, new(1991, 12, 2), new(2021, 10, 11), "9878123456")
    ];

    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        var db = services.GetRequiredService<PmsDbContext>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var config = services.GetRequiredService<IConfiguration>();
        var clock = services.GetRequiredService<TimeProvider>();
        var log = services.GetService<ILoggerFactory>()?.CreateLogger("SampleData");

        if (await db.Employees.AnyAsync(e => e.EmployeeCode == "EMP0014", ct))
            return; // already seeded

        var password = config["Seed:SamplePassword"] ?? "Demo@2026";
        var today = IstTime.ToIstDate(clock.GetUtcNow().UtcDateTime);
        var departments = await db.Departments.ToDictionaryAsync(d => d.Name, d => d.Id, ct);
        var types = await db.LeaveTypes.ToDictionaryAsync(t => t.Code, t => t.Id, ct);

        // ---- people ----
        var staff = new Dictionary<string, Employee>();
        foreach (var p in People)
        {
            var email = $"{p.First}.{p.Last}@company.com".ToLowerInvariant();
            var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, MustChangePassword = false };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
                throw new InvalidOperationException($"Could not create sample user {email}: " + string.Join("; ", created.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(user, p.Role);

            var employee = new Employee
            {
                UserId = user.Id, EmployeeCode = p.Code, FirstName = p.First, LastName = p.Last, Email = email, Mobile = p.Mobile,
                DepartmentId = departments[p.Department], Designation = p.Designation, DateOfJoining = p.Joined,
                DateOfBirth = p.Born, IsActive = p.Active
            };
            db.Employees.Add(employee);
            staff[p.First] = employee;
        }
        await db.SaveChangesAsync(ct);

        var priya = staff["Priya"];
        var rahul = staff["Rahul"];

        // ---- calendar: the design's holidays and the town hall ----
        void AddEventIfMissing(string title, CalendarEventType type, DateOnly date)
        {
            if (!db.CalendarEvents.Local.Any(e => e.Title == title) && !db.CalendarEvents.Any(e => e.Title == title))
                db.CalendarEvents.Add(new CalendarEvent { Title = title, EventType = type, StartDate = date, EndDate = date, CreatedByEmployeeId = priya.Id });
        }
        AddEventIfMissing("Guru Nanak Jayanti", CalendarEventType.Holiday, new DateOnly(2026, 11, 14));
        AddEventIfMissing("Christmas", CalendarEventType.Holiday, new DateOnly(2026, 12, 25));
        AddEventIfMissing("Quarterly Town Hall", CalendarEventType.Event, new DateOnly(2026, 11, 10));

        // ---- working days either side of today ----
        DateOnly Prev(DateOnly d) { do d = d.AddDays(-1); while (DayStatusCalculator.IsWeekend(d)); return d; }
        DateOnly Next(DateOnly d) { do d = d.AddDays(1); while (DayStatusCalculator.IsWeekend(d)); return d; }
        var d1 = Prev(today); var d2 = Prev(d1); var d3 = Prev(d2); var d4 = Prev(d3); var d5 = Prev(d4);
        var firstAhead = DayStatusCalculator.IsWeekend(today) ? Next(today) : today;

        // ---- Rahul's recent days, as in the Attendance mockup ----
        AddDay(db, rahul, d1, (9, 15), (18, 20), (BreakType.Lunch, 13, 0, 45), (BreakType.Tea, 16, 0, 17));   // Full Day, 8h 03m
        AddDay(db, rahul, d2, (9, 40), (17, 10), (BreakType.Lunch, 13, 0, 45));                               // Short Day, 6h 45m
        // d3: on approved Sick Leave (below)
        AddDay(db, rahul, d4, (9, 20), null, (BreakType.Lunch, 13, 0, 40));                                   // Missed Checkout
        AddDay(db, rahul, d5, (9, 5), (18, 35), (BreakType.Lunch, 13, 0, 50));                                // Full Day, 8h 40m

        // ---- the rest of the team, so the HR attendance report has something to show ----
        AddDay(db, staff["Sneha"], d1, (9, 5), (18, 35), (BreakType.Lunch, 13, 0, 50));
        AddDay(db, staff["Arjun"], d1, (9, 40), (17, 10), (BreakType.Lunch, 13, 0, 45));
        AddDay(db, staff["Karan"], d1, (9, 20), null, (BreakType.Lunch, 13, 0, 40));
        AddDay(db, staff["Divya"], d1, (9, 5), (18, 35), (BreakType.Lunch, 13, 0, 50));
        AddDay(db, staff["Mohit"], d2, (9, 15), (18, 20), (BreakType.Lunch, 13, 0, 45));

        // ---- four earlier weeks of working days, so reports and timesheets are not mostly "Absent" ----
        // A fixed rotation of arrival times, breaks and the odd short day keeps the data varied but repeatable.
        var history = new[] { staff["Rahul"], staff["Sneha"], staff["Arjun"], staff["Karan"], staff["Divya"], staff["Anita"], priya };
        var day = d5;
        for (var n = 0; n < 20; n++)
        {
            day = Prev(day);
            for (var i = 0; i < history.Length; i++)
            {
                var person = history[i];
                if (day < person.DateOfJoining) continue;
                var k = n * 7 + i;
                if (k % 11 == 5) continue;                                   // an occasional absence
                var inMinutes = 9 * 60 + 2 + k * 7 % 38;                     // 09:02 - 09:39
                var shortDay = k % 9 == 4;
                var outMinutes = shortDay ? 17 * 60 + 5 : 18 * 60 + 5 + k * 5 % 40;
                AddDay(db, person, day, (inMinutes / 60, inMinutes % 60), (outMinutes / 60, outMinutes % 60),
                    (BreakType.Lunch, 13, 0, 35 + k * 3 % 16));
            }
        }

        // ---- leave: balances 10/12 Casual, 5/6 Sick, 12/12 Earned for Rahul ----
        LeaveRequest Leave(Employee e, string code, DateOnly from, DateOnly to, decimal days, LeaveStatus status, string reason,
            bool half = false, string? comment = null, int daysAgoApplied = 1)
        {
            var leave = new LeaveRequest
            {
                EmployeeId = e.Id, LeaveTypeId = types[code], FromDate = from, ToDate = to, TotalDays = days, Status = status, Reason = reason,
                IsHalfDay = half, HalfDaySession = half ? HalfDaySession.SecondHalf : null,
                AppliedAtUtc = clock.GetUtcNow().UtcDateTime.AddDays(-daysAgoApplied).AddMinutes(-(int)e.Id),
                ReviewedByEmployeeId = status is LeaveStatus.Approved or LeaveStatus.Rejected ? priya.Id : null,
                ReviewedAtUtc = status is LeaveStatus.Approved or LeaveStatus.Rejected ? clock.GetUtcNow().UtcDateTime.AddDays(-daysAgoApplied + 1) : null,
                ReviewComment = comment
            };
            db.LeaveRequests.Add(leave);
            return leave;
        }

        Leave(rahul, "SL", d3, d3, 1, LeaveStatus.Approved, "Fever and a doctor's appointment", daysAgoApplied: 6);
        var rejectedStart = d5;
        for (var i = 0; i < 10; i++)
            rejectedStart = Prev(rejectedStart);   // a couple of weeks back
        var rejectedMid = Next(rejectedStart);
        var rejectedEnd = Next(rejectedMid);
        Leave(rahul, "EL", rejectedStart, rejectedEnd, 3, LeaveStatus.Rejected, "Visiting family for a few days", comment: "Project deadline that week", daysAgoApplied: 14);

        var monday = Next(firstAhead.AddDays(6 - (int)firstAhead.DayOfWeek));   // the Monday after this week
        var tue = Next(monday);
        Leave(rahul, "CL", monday, tue, 2, LeaveStatus.Pending, "Family function", daysAgoApplied: 1);                               // 2 pending days
        Leave(staff["Karan"], "SL", firstAhead, firstAhead, 1, LeaveStatus.Pending, "Fever", daysAgoApplied: 0);
        var arjunFrom = Next(Next(tue)); var arjunTo = Next(Next(arjunFrom));
        Leave(staff["Arjun"], "EL", arjunFrom, arjunTo, 3, LeaveStatus.Pending, "Travel");
        var divyaHalf = Next(arjunTo);
        Leave(staff["Divya"], "CL", divyaHalf, divyaHalf, 0.5m, LeaveStatus.Pending, "Personal work", half: true);
        var anitaFrom = Next(divyaHalf); var anitaTo = Next(Next(Next(Next(anitaFrom))));
        Leave(staff["Anita"], "UL", anitaFrom, anitaTo, 5, LeaveStatus.Pending, "Personal reasons");

        // people away today, so "Who's on leave" is not empty
        Leave(staff["Divya"], "EL", firstAhead, Next(Next(firstAhead)), 3, LeaveStatus.Approved, "Family trip", daysAgoApplied: 5);
        Leave(staff["Anita"], "CL", firstAhead, firstAhead, 1, LeaveStatus.Approved, "Home repairs", daysAgoApplied: 3);

        // ---- bells, as in the Notifications mockup ----
        string Fmt(DateOnly from, DateOnly? to = null) => DisplayText.DateRange(from, to ?? from);
        void Note(Employee to, NotificationType type, string title, string message, string link, bool read = false) =>
            db.Notifications.Add(new Notification { RecipientEmployeeId = to.Id, Type = type, Title = title, Message = message, Link = link, IsRead = read });
        Note(rahul, NotificationType.LeaveApproved, "Leave approved", $"Your Sick Leave for {Fmt(d3)} was approved", "/leaves");
        Note(rahul, NotificationType.CalendarItemAdded, "New holiday", "New holiday: Guru Nanak Jayanti, 14 Nov", "/calendar");
        Note(rahul, NotificationType.LeaveRejected, "Leave rejected", $"Your leave for {Fmt(rejectedStart, rejectedEnd)} was rejected: Project deadline that week", "/leaves", read: true);
        Note(rahul, NotificationType.MissedCheckout, "Missed checkout", $"You did not check out on {Fmt(d4)}", "/attendance", read: true);
        Note(priya, NotificationType.LeaveApplied, "New leave request", $"Rahul Patil applied for 2 days Casual Leave ({Fmt(monday, tue)})", "/hr/leaves");
        Note(priya, NotificationType.LeaveApplied, "New leave request", $"Karan Shah applied for 1 day Sick Leave ({Fmt(firstAhead)})", "/hr/leaves");
        Note(priya, NotificationType.MissedCheckout, "Missed checkout", $"Karan Shah did not check out on {Fmt(d1)}", "/hr/attendance");

        await db.SaveChangesAsync(ct);
        log?.LogInformation("Sample data created: {Count} people, password for all is set from Seed:SamplePassword", People.Length);
    }

    /// <summary>One attendance day. Minutes and status are worked out with the same rules the app uses.</summary>
    private static void AddDay(PmsDbContext db, Employee e, DateOnly date, (int H, int M) checkIn, (int H, int M)? checkOut,
        params (BreakType Type, int H, int M, int Minutes)[] breaks)
    {
        var settings = WorkSettings.Default;
        var record = new AttendanceRecord { EmployeeId = e.Id, WorkDate = date, CheckInUtc = IstTime.ToUtc(date, new TimeOnly(checkIn.H, checkIn.M)) };

        foreach (var b in breaks)
        {
            var start = IstTime.ToUtc(date, new TimeOnly(b.H, b.M));
            record.Breaks.Add(new AttendanceBreak
            {
                BreakType = b.Type, StartUtc = start, EndUtc = start.AddMinutes(b.Minutes), Minutes = b.Minutes,
                ExceededLimit = WorkTimeCalculator.ExceedsBreakLimit(b.Type, b.Minutes, settings)
            });
        }
        record.BreakMinutes = breaks.Sum(b => b.Minutes);

        if (checkOut is { } o)
        {
            record.CheckOutUtc = IstTime.ToUtc(date, new TimeOnly(o.H, o.M));
            record.WorkedMinutes = WorkTimeCalculator.WorkedMinutes(record.CheckInUtc, record.CheckOutUtc.Value, record.BreakMinutes);
            record.Status = DayStatusCalculator.ForWorkedDay(false, record.WorkedMinutes, settings);
        }
        else
        {
            record.Status = AttendanceStatus.MissedCheckout;   // never checked out: worked time stays empty until HR corrects it
        }

        record.IsLate = LateMarkCalculator.IsLate(record.CheckInUtc, settings.LateAfterMinutes, nonWorkingDay: false, onFullDayLeave: false, onFirstHalfLeave: false);
        db.AttendanceRecords.Add(record);
    }
}
