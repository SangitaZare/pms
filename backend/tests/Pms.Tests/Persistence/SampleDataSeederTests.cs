using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Common;
using Pms.Application.Leaves;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure;
using Pms.Infrastructure.Attendance;
using Pms.Infrastructure.Identity;
using Pms.Infrastructure.Leaves;
using Pms.Infrastructure.Persistence;

namespace Pms.Tests.Persistence;

public class SampleDataSeederTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly PmsDbContext _db;
    private readonly Clock _clock = new(new DateTimeOffset(2026, 11, 3, 9, 30, 0, TimeSpan.FromHours(5.5)));   // Tuesday 3 Nov 2026, 9:30 AM IST

    public SampleDataSeederTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<TimeProvider>(_clock);
        services.AddDbContext<PmsDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddPmsIdentity();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<PmsDbContext>();

        DbSeeder.SeedAsync(_scope.ServiceProvider).GetAwaiter().GetResult();
        SampleDataSeeder.SeedAsync(_scope.ServiceProvider).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private Employee Person(string code) => _db.Employees.AsNoTracking().Single(e => e.EmployeeCode == code);

    private sealed class Caller(Employee e, string role) : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public string UserId => e.UserId;
        public int EmployeeId => e.Id;
        public string Role => role;
        public bool IsInRole(string r) => r == role;
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // ---------- people ----------

    [Fact]
    public async Task The_people_from_the_mockups_exist_with_the_right_roles_and_departments()
    {
        Assert.Equal(8, await _db.Employees.CountAsync());
        var priya = Person("EMP0002");
        Assert.Equal("Priya Shah", priya.FullName);
        Assert.Equal("HR Manager", priya.Designation);

        var users = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await users.IsInRoleAsync((await users.FindByIdAsync(priya.UserId))!, Roles.HR));
        Assert.True(await users.IsInRoleAsync((await users.FindByIdAsync(Person("EMP0014").UserId))!, Roles.Employee));

        var departments = await _db.Employees.Include(e => e.Department).ToDictionaryAsync(e => e.EmployeeCode, e => e.Department!.Name);
        Assert.Equal("Engineering", departments["EMP0014"]);
        Assert.Equal("Sales", departments["EMP0021"]);
        Assert.Equal("Finance", departments["EMP0008"]);
        Assert.Equal("Human Resources", departments["EMP0002"]);
    }

    [Fact]
    public async Task Mohit_is_inactive_as_in_the_employees_mockup_and_the_rest_are_active()
    {
        Assert.False(Person("EMP0019").IsActive);
        Assert.Equal(7, await _db.Employees.CountAsync(e => e.IsActive));
    }

    [Fact]
    public async Task Everyone_can_sign_in_with_the_demo_password_without_a_forced_change()
    {
        var users = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var e in await _db.Employees.ToListAsync())
        {
            var user = (await users.FindByIdAsync(e.UserId))!;
            Assert.True(await users.CheckPasswordAsync(user, "Demo@2026"), e.Email);
            Assert.False(user.MustChangePassword);
        }
    }

    // ---------- what the screens will show ----------

    [Fact]
    public async Task Rahuls_balances_match_the_leave_mockup()
    {
        var rahul = Person("EMP0014");
        var leaves = new LeaveService(_db, new Caller(rahul, Roles.Employee), new NotificationPublisher(_db), _clock, NullLogger<LeaveService>.Instance);

        var balances = (await leaves.GetBalanceAsync(null)).Balances.ToDictionary(b => b.Code);

        Assert.Equal(10m, balances["CL"].Available);   // 10 of 12 left (2 pending)
        Assert.Equal(5m, balances["SL"].Available);    // 5 of 6 left (1 used)
        Assert.Equal(12m, balances["EL"].Available);   // untouched: the rejected request does not count
        Assert.Equal(0m, balances["UL"].Used);

        var mine = await leaves.GetMyAsync(null);
        Assert.Equal(new[] { LeaveStatus.Pending, LeaveStatus.Approved, LeaveStatus.Rejected }, mine.OrderByDescending(m => m.AppliedAtUtc).Select(m => m.Status).ToArray());
        Assert.Equal("Project deadline that week", mine.Single(m => m.Status == LeaveStatus.Rejected).ReviewComment);
        Assert.Equal("Priya Shah", mine.Single(m => m.Status == LeaveStatus.Approved).ReviewedBy);
    }

    [Fact]
    public async Task Rahuls_timesheet_shows_the_four_kinds_of_day_from_the_attendance_mockup()
    {
        var rahul = Person("EMP0014");
        var attendance = new AttendanceService(_db, new Caller(rahul, Roles.Employee), new WorkSettingsProvider(_db), new NotificationPublisher(_db), _clock, NullLogger<AttendanceService>.Instance);

        var rows = (await attendance.GetMyTimesheetAsync("2026-11")).Rows.Concat((await attendance.GetMyTimesheetAsync("2026-10")).Rows)
            .Where(r => r.Date < new DateOnly(2026, 11, 3) && r.Status != AttendanceStatus.HolidayWeekend && r.Date >= new DateOnly(2026, 10, 26))
            .OrderByDescending(r => r.Date).ToList();

        // Mon 2 Nov, Fri 30, Thu 29, Wed 28, Tue 27 Oct: Full, Short, On Leave, Missed Checkout, Full
        Assert.Equal(new[] { AttendanceStatus.FullDay, AttendanceStatus.ShortDay, AttendanceStatus.OnLeave, AttendanceStatus.MissedCheckout, AttendanceStatus.FullDay },
            rows.Select(r => r.Status).Take(5).ToArray());
        Assert.Equal(483, rows[0].WorkedMinutes);   // 8h 03m
        Assert.Equal(405, rows[1].WorkedMinutes);   // 6h 45m
        Assert.Equal(62, rows[0].BreakMinutes);
        Assert.Null(rows[3].WorkedMinutes);          // a missed checkout has no worked time
        Assert.Equal(520, rows[4].WorkedMinutes);   // 8h 40m
    }

    [Fact]
    public async Task The_HR_queue_has_five_pending_requests_like_the_dashboard_tile()
    {
        var priya = Person("EMP0002");
        var leaves = new LeaveService(_db, new Caller(priya, Roles.HR), new NotificationPublisher(_db), _clock, NullLogger<LeaveService>.Instance);

        var pending = await leaves.ListAsync(new LeaveListQuery(LeaveStatus.Pending));

        Assert.Equal(5, pending.Total);
        Assert.Equal(new[] { "Arjun Mehta", "Divya Nair", "Karan Shah", "Rahul Patil", "Anita Desai" }.OrderBy(n => n),
            pending.Items.Select(i => i.EmployeeName).OrderBy(n => n));
    }

    [Fact]
    public async Task Someone_is_on_leave_today_so_the_HR_dashboard_is_not_empty()
    {
        var priya = Person("EMP0002");
        var leaves = new LeaveService(_db, new Caller(priya, Roles.HR), new NotificationPublisher(_db), _clock, NullLogger<LeaveService>.Instance);
        var today = new DateOnly(2026, 11, 3);

        var away = await leaves.GetOnLeaveAsync(today, today);

        Assert.Equal(new[] { "Anita Desai", "Divya Nair" }, away.Select(a => a.EmployeeName).OrderBy(n => n).ToArray());
    }

    [Fact]
    public async Task Birthdays_and_the_design_events_appear_on_the_calendar()
    {
        var titles = await _db.CalendarEvents.Select(e => e.Title).ToListAsync();
        Assert.Contains("Guru Nanak Jayanti", titles);
        Assert.Contains("Christmas", titles);
        Assert.Contains("Quarterly Town Hall", titles);
        Assert.Equal(new DateOnly(1996, 11, 8), Person("EMP0021").DateOfBirth);   // Sneha, 8 Nov
        Assert.Equal(new DateOnly(1995, 11, 21), Person("EMP0032").DateOfBirth);  // Arjun, 21 Nov
    }

    [Fact]
    public async Task The_bells_have_the_notifications_from_the_mockup()
    {
        var rahul = Person("EMP0014");
        var mine = await _db.Notifications.Where(n => n.RecipientEmployeeId == rahul.Id).ToListAsync();

        Assert.Equal(2, mine.Count(n => !n.IsRead));
        Assert.Contains(mine, n => n.Message.StartsWith("Your Sick Leave for") && n.Message.EndsWith("was approved"));
        Assert.Contains(mine, n => n.Message == "New holiday: Guru Nanak Jayanti, 14 Nov");
        Assert.Contains(mine, n => n.Message.EndsWith("rejected: Project deadline that week"));
    }

    // ---------- safety ----------

    [Fact]
    public async Task Seeding_twice_changes_nothing()
    {
        var counts = async () => (await _db.Employees.CountAsync(), await _db.LeaveRequests.CountAsync(),
            await _db.AttendanceRecords.CountAsync(), await _db.Notifications.CountAsync(), await _db.CalendarEvents.CountAsync());
        var before = await counts();

        await SampleDataSeeder.SeedAsync(_scope.ServiceProvider);

        Assert.Equal(before, await counts());
    }

    [Fact]
    public async Task Nothing_is_dated_in_the_future_that_should_be_in_the_past()
    {
        var today = new DateOnly(2026, 11, 3);
        Assert.All(await _db.AttendanceRecords.ToListAsync(), r => Assert.True(r.WorkDate < today, $"{r.WorkDate} is not before today"));
        Assert.All(await _db.AttendanceRecords.ToListAsync(), r => Assert.False(DayStatusCalculator.IsWeekend(r.WorkDate)));
        Assert.All(await _db.LeaveRequests.Where(l => l.Status == LeaveStatus.Pending).ToListAsync(), l => Assert.True(l.FromDate >= today));
    }
}
