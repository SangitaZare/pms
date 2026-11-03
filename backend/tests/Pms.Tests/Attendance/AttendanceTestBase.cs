using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Common;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure.Attendance;
using Pms.Infrastructure.Persistence;

namespace Pms.Tests.Attendance;

/// <summary>Shared setup: an in-memory database, a clock the test moves by hand (in IST), and three people.</summary>
public abstract class AttendanceTestBase : IDisposable
{
    protected readonly PmsDbContext Db;
    protected readonly TestClock Clock = new();
    protected readonly TestCaller Caller = new();
    protected readonly AttendanceService Service;
    protected readonly Employee Rahul;   // plain Employee, EMP0014
    protected readonly Employee Priya;   // HR
    protected readonly Employee Sneha;   // second Employee
    protected readonly Employee Admin;
    private readonly int _department;

    protected AttendanceTestBase()
    {
        Db = new PmsDbContext(new DbContextOptionsBuilder<PmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        foreach (var role in new[] { Roles.Admin, Roles.HR, Roles.Employee })
            Db.Roles.Add(new IdentityRole { Id = role, Name = role });
        var department = new Department { Name = "Engineering" };
        Db.Departments.Add(department);
        Db.SaveChanges();
        _department = department.Id;

        Rahul = AddPerson("EMP0014", "Rahul", "Patil", Roles.Employee);
        Priya = AddPerson("EMP0002", "Priya", "Shah", Roles.HR);
        Sneha = AddPerson("EMP0021", "Sneha", "Kulkarni", Roles.Employee);
        Admin = AddPerson("EMP0001", "System", "Admin", Roles.Admin);

        Clock.SetIst(2026, 11, 3, 9, 30); // Tuesday
        Caller.Become(Rahul);
        Service = NewService();
    }

    protected AttendanceService NewService() => new(Db, Caller, new WorkSettingsProvider(Db), new NotificationPublisher(Db),
        Clock, NullLogger<AttendanceService>.Instance);

    protected Employee AddPerson(string code, string first, string last, string role, DateOnly? joined = null)
    {
        var userId = Guid.NewGuid().ToString();
        Db.UserRoles.Add(new IdentityUserRole<string> { UserId = userId, RoleId = role });
        var employee = new Employee
        {
            UserId = userId, EmployeeCode = code, FirstName = first, LastName = last, Email = $"{first}.{last}@company.com".ToLower(),
            Mobile = "9876543210", DepartmentId = _department, Designation = "Staff",
            DateOfJoining = joined ?? new DateOnly(2023, 6, 12), DateOfBirth = new DateOnly(1995, 1, 1)
        };
        Db.Employees.Add(employee);
        Db.SaveChanges();
        return employee;
    }

    /// <summary>Runs the next steps as this person.</summary>
    protected void As(Employee e) => Caller.Become(e);

    protected void AddHoliday(DateOnly start, DateOnly? end = null, string title = "Holiday") =>
        AddEvent(start, end, title, CalendarEventType.Holiday);

    protected void AddEvent(DateOnly start, DateOnly? end, string title, CalendarEventType type)
    {
        Db.CalendarEvents.Add(new CalendarEvent { Title = title, EventType = type, StartDate = start, EndDate = end ?? start, CreatedByEmployeeId = Priya.Id });
        Db.SaveChanges();
    }

    protected void AddLeave(Employee e, DateOnly from, DateOnly to, bool half = false, LeaveStatus status = LeaveStatus.Approved)
    {
        Db.LeaveRequests.Add(new LeaveRequest
        {
            EmployeeId = e.Id, LeaveTypeId = 1, FromDate = from, ToDate = to, IsHalfDay = half,
            HalfDaySession = half ? HalfDaySession.FirstHalf : null, TotalDays = half ? 0.5m : 1, Reason = "Family function", Status = status
        });
        Db.SaveChanges();
    }

    protected static DateOnly D(int day, int month = 11) => new(2026, month, day);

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

    public void Dispose() => Db.Dispose();

    protected sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now;
        public void SetIst(int y, int mo, int d, int h, int mi, int s = 0) =>
            _now = new DateTimeOffset(IstTime.ToUtc(new DateOnly(y, mo, d), new TimeOnly(h, mi, s)), TimeSpan.Zero);
        public void Advance(TimeSpan by) => _now += by;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    protected sealed class TestCaller : ICurrentUser
    {
        public string Role { get; private set; } = Roles.Employee;
        public int EmployeeId { get; private set; }
        public bool IsAuthenticated => true;
        public string UserId => "user";
        public bool IsInRole(string role) => Role == role;
        public void Become(Employee e) => (EmployeeId, Role) = (e.Id, RoleOf(e));

        // The test people's codes tell their role: EMP0001 Admin, EMP0002 HR, everyone else Employee.
        private static string RoleOf(Employee e) => e.EmployeeCode switch { "EMP0002" => Roles.HR, "EMP0001" => Roles.Admin, _ => Roles.Employee };
    }
}
