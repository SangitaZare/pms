using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Application.Leaves;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Leaves;

/// <summary>
/// Leave types, balances and an employee's own applications. Balances are calculated from the requests
/// (Available = Quota - Approved - Pending) and never stored, so they cannot drift. HR decisions are in LeaveService.Decisions.cs.
/// </summary>
public partial class LeaveService(
    PmsDbContext db,
    ICurrentUser caller,
    INotificationPublisher notifier,
    TimeProvider clock,
    ILogger<LeaveService> log) : ILeaveService
{
    public const int MaxWorkingDaysPerRequest = 30;
    private const int MaxDaysAhead = 366;
    private const int ApplyAttempts = 3;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => IstTime.ToIstDate(Now);

    /// <summary>Unpaid leave has no limit; a paid type is limited by its yearly quota.</summary>
    private static bool IsLimited(LeaveType t) => t.IsPaid && t.AnnualQuota is not null;

    // ---------- leave types ----------

    public async Task<IReadOnlyList<LeaveTypeDto>> GetTypesAsync(bool includeInactive, CancellationToken ct = default) =>
        await db.LeaveTypes.AsNoTracking().Where(t => includeInactive || t.IsActive).OrderBy(t => t.Id)
            .Select(t => new LeaveTypeDto(t.Id, t.Name, t.Code, t.AnnualQuota, t.IsPaid, t.AllowHalfDay, t.MaxBackDays, t.IsActive))
            .ToListAsync(ct);

    public async Task<LeaveTypeDto> UpdateTypeAsync(int id, UpdateLeaveTypeRequest request, CancellationToken ct = default)
    {
        var type = await db.LeaveTypes.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Leave type not found.");
        var name = EmployeeText.Squash(request.Name);
        if (await db.LeaveTypes.AnyAsync(t => t.Id != id && t.Name.ToLower() == name.ToLower(), ct))
            throw new ValidationAppException("name", "A leave type with this name already exists.");

        type.Name = name;
        type.IsPaid = request.IsPaid;
        type.AnnualQuota = request.IsPaid ? request.AnnualQuota : null; // unpaid leave has no limit
        type.AllowHalfDay = request.AllowHalfDay;
        type.MaxBackDays = request.MaxBackDays;
        type.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);

        log.LogInformation("Leave type {Code} updated by {CallerEmployeeId}", type.Code, caller.EmployeeId);
        return new LeaveTypeDto(type.Id, type.Name, type.Code, type.AnnualQuota, type.IsPaid, type.AllowHalfDay, type.MaxBackDays, type.IsActive);
    }

    // ---------- balance and calculation ----------

    public async Task<LeaveBalancesDto> GetBalanceAsync(int? year, CancellationToken ct = default)
    {
        var y = ValidYear(year);
        var usage = await UsageAsync(caller.EmployeeId, y, exceptRequestId: null, ct);
        var types = await db.LeaveTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Id).ToListAsync(ct);

        var balances = types.Select(t =>
        {
            usage.TryGetValue(t.Id, out var u);
            var limited = IsLimited(t);
            return new LeaveBalanceDto(t.Id, t.Name, t.Code, limited ? t.AnnualQuota : null, u.Approved, u.Pending,
                limited ? LeaveDayCalculator.Available(t.AnnualQuota, u.Approved, u.Pending) : null, t.IsPaid, t.AllowHalfDay);
        }).ToList();
        return new LeaveBalancesDto(y, balances);
    }

    public async Task<LeaveCalculationDto> CalculateAsync(CalculateLeaveRequest request, CancellationToken ct = default)
    {
        var holidays = await HolidaysAsync(request.From, request.To, ct);
        var days = LeaveDayCalculator.CountWorkingDays(request.From, request.To, holidays, request.HalfDay);
        var calendarDays = request.To.DayNumber - request.From.DayNumber + 1;
        var skipped = request.HalfDay ? (days > 0 ? 0 : 1) : calendarDays - (int)days;

        decimal? before = null, after = null;
        var exceeds = false;
        if (request.LeaveTypeId is { } typeId)
        {
            var type = await db.LeaveTypes.AsNoTracking().SingleOrDefaultAsync(t => t.Id == typeId, ct)
                ?? throw new ValidationAppException("leaveTypeId", "Choose a valid leave type.");
            if (IsLimited(type))
            {
                var usage = await UsageAsync(caller.EmployeeId, request.From.Year, null, ct);
                usage.TryGetValue(type.Id, out var u);
                before = LeaveDayCalculator.Available(type.AnnualQuota, u.Approved, u.Pending);
                after = before - days;
                exceeds = days > before;
            }
        }

        return new LeaveCalculationDto(request.From, request.To, request.HalfDay, days, skipped, before, after, exceeds, days > MaxWorkingDaysPerRequest);
    }

    // ---------- own requests ----------

    public async Task<IReadOnlyList<LeaveRequestDto>> GetMyAsync(int? year, CancellationToken ct = default)
    {
        var rows = Rows().Where(r => r.Request.EmployeeId == caller.EmployeeId);
        if (year is not null)
        {
            var y = ValidYear(year);
            rows = rows.Where(r => r.Request.FromDate >= new DateOnly(y, 1, 1) && r.Request.FromDate <= new DateOnly(y, 12, 31));
        }

        var list = await rows.OrderByDescending(r => r.Request.AppliedAtUtc).ThenByDescending(r => r.Request.Id).Take(200).ToListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    public async Task<LeaveRequestDto> ApplyAsync(ApplyLeaveRequest request, CancellationToken ct = default)
    {
        // Two applications by the same person at once could each pass the balance check. The employee row's version
        // makes the second one fail its save; it then starts over and sees the first, so it is judged correctly.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await TryApplyAsync(request, ct);
            }
            catch (DbUpdateConcurrencyException) when (attempt < ApplyAttempts)
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<LeaveRequestDto> TryApplyAsync(ApplyLeaveRequest request, CancellationToken ct)
    {
        var employee = await db.Employees.SingleOrDefaultAsync(e => e.Id == caller.EmployeeId, ct);
        if (employee is not { IsActive: true })
            throw new ForbiddenException("Your account is inactive. Please contact HR.", "account_inactive");

        var type = await db.LeaveTypes.AsNoTracking().SingleOrDefaultAsync(t => t.Id == request.LeaveTypeId, ct);
        if (type is not { IsActive: true })
            throw new ValidationAppException("leaveTypeId", "Choose a valid leave type.");
        if (request.IsHalfDay && !type.AllowHalfDay)
            throw new ValidationAppException("isHalfDay", $"{type.Name} cannot be taken as a half day.");

        var today = Today;
        if (request.FromDate < today)
        {
            if (type.MaxBackDays == 0)
                throw new ValidationAppException("fromDate", $"Past dates are not allowed for {type.Name}.");
            if (request.FromDate < today.AddDays(-type.MaxBackDays))
                throw new ValidationAppException("fromDate", $"{type.Name} can be applied up to {type.MaxBackDays} days back.");
        }
        if (request.FromDate > today.AddDays(MaxDaysAhead))
            throw new ValidationAppException("fromDate", "You can apply up to 12 months ahead.");
        if (request.FromDate < employee.DateOfJoining)
            throw new ValidationAppException("fromDate", "Leave cannot start before your joining date.");
        if (request.FromDate.Year != request.ToDate.Year)
            throw new ValidationAppException("toDate", "Leave cannot span two calendar years. Apply separately for each year.");

        var holidays = await HolidaysAsync(request.FromDate, request.ToDate, ct);
        var days = LeaveDayCalculator.CountWorkingDays(request.FromDate, request.ToDate, holidays, request.IsHalfDay);
        if (days == 0)
            throw new ValidationAppException("fromDate", "The selected dates fall on weekends or holidays, so no leave is needed.");
        if (days > MaxWorkingDaysPerRequest)
            throw new ValidationAppException("toDate", $"A single request can cover at most {MaxWorkingDaysPerRequest} working days.");

        await EnsureNoOverlapAsync(employee.Id, request, holidays, ct);

        if (IsLimited(type))
        {
            var usage = await UsageAsync(employee.Id, request.FromDate.Year, null, ct);
            usage.TryGetValue(type.Id, out var u);
            var available = LeaveDayCalculator.Available(type.AnnualQuota, u.Approved, u.Pending)!.Value;
            if (days > available)
                throw new BusinessRuleException(
                    $"Not enough {type.Name} balance. You have {DisplayText.Days(Math.Max(0, available))} available and this request needs {DisplayText.Days(days)}.",
                    "insufficient_balance");
        }

        var leave = new LeaveRequest
        {
            EmployeeId = employee.Id,
            LeaveTypeId = type.Id,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            IsHalfDay = request.IsHalfDay,
            HalfDaySession = request.IsHalfDay ? request.HalfDaySession : null,
            TotalDays = days,
            Reason = request.Reason.Trim(),
            Status = LeaveStatus.Pending,
            AppliedAtUtc = Now
        };
        db.LeaveRequests.Add(leave);
        employee.UpdatedAtUtc = Now; // touches the employee row so its version check serialises this person's applications

        await NotifyHrAsync(employee, NotificationType.LeaveApplied, "New leave request",
            request.IsHalfDay
                ? $"{employee.FullName} applied for half day {type.Name} ({DisplayText.Date(leave.FromDate)})"
                : $"{employee.FullName} applied for {DisplayText.Days(days)} {type.Name} ({DisplayText.DateRange(leave.FromDate, leave.ToDate)})", ct);

        await db.SaveChangesAsync(ct);
        log.LogInformation("Leave {LeaveId} applied by employee {EmployeeId}: {Days} day(s) of {Type}", leave.Id, employee.Id, days, type.Code);
        return ToDto(await Rows().SingleAsync(r => r.Request.Id == leave.Id, ct));
    }

    public async Task<LeaveRequestDto> CancelAsync(int id, CancellationToken ct = default)
    {
        var leave = await db.LeaveRequests.Include(l => l.LeaveType).Include(l => l.Employee)
            .SingleOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Leave request not found.");
        if (leave.EmployeeId != caller.EmployeeId)
            throw new ForbiddenException("You can cancel only your own requests.");
        if (leave.Status != LeaveStatus.Pending)
            throw new BusinessRuleException("Only a pending request can be cancelled. Ask HR to revoke approved leave.", "not_pending");

        leave.Status = LeaveStatus.Cancelled;
        await NotifyHrAsync(leave.Employee!, NotificationType.LeaveCancelledByEmployee, "Leave cancelled",
            $"{leave.Employee!.FullName} cancelled their leave for {DisplayText.DateRange(leave.FromDate, leave.ToDate)}", ct);
        await SaveAsync(ct);

        return ToDto(await Rows().SingleAsync(r => r.Request.Id == id, ct));
    }

    // ---------- helpers shared with the decisions file ----------

    private sealed class Row
    {
        public LeaveRequest Request { get; init; } = null!;
        public string LeaveType { get; init; } = string.Empty;
        public string EmployeeCode { get; init; } = string.Empty;
        public string EmployeeFirst { get; init; } = string.Empty;
        public string EmployeeLast { get; init; } = string.Empty;
        public string? ReviewerFirst { get; init; }
        public string? ReviewerLast { get; init; }
    }

    // Object-initializer projection (not a constructor) so filters added afterwards still translate to SQL.
    private IQueryable<Row> Rows() =>
        from l in db.LeaveRequests.AsNoTracking()
        join t in db.LeaveTypes on l.LeaveTypeId equals t.Id
        join e in db.Employees on l.EmployeeId equals e.Id
        join rv in db.Employees on l.ReviewedByEmployeeId equals (int?)rv.Id into reviewers
        from rv in reviewers.DefaultIfEmpty()
        select new Row
        {
            Request = l,
            LeaveType = t.Name,
            EmployeeCode = e.EmployeeCode,
            EmployeeFirst = e.FirstName,
            EmployeeLast = e.LastName,
            ReviewerFirst = rv == null ? null : rv.FirstName,
            ReviewerLast = rv == null ? null : rv.LastName
        };

    private LeaveRequestDto ToDto(Row r)
    {
        var l = r.Request;
        var mine = l.EmployeeId == caller.EmployeeId;
        return new LeaveRequestDto(
            l.Id, l.EmployeeId, r.EmployeeCode, $"{r.EmployeeFirst} {r.EmployeeLast}", l.LeaveTypeId, r.LeaveType,
            l.FromDate, l.ToDate, l.IsHalfDay, l.HalfDaySession, l.TotalDays, l.Reason, l.Status, l.AppliedAtUtc,
            r.ReviewerFirst is null ? null : $"{r.ReviewerFirst} {r.ReviewerLast}", l.ReviewedAtUtc, l.ReviewComment,
            CanCancel: mine && l.Status == LeaveStatus.Pending,
            CanRevoke: !mine && l.Status == LeaveStatus.Approved && l.FromDate > Today);
    }

    private async Task<IReadOnlySet<DateOnly>> HolidaysAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var ranges = await db.CalendarEvents.AsNoTracking()
            .Where(e => e.EventType == CalendarEventType.Holiday && e.StartDate <= to && e.EndDate >= from)
            .Select(e => new { e.StartDate, e.EndDate }).ToListAsync(ct);
        return LeaveDayCalculator.ExpandHolidays(ranges.Select(r => (r.StartDate, r.EndDate)));
    }

    /// <summary>Approved and pending days per leave type for one calendar year, attributed to the year the leave starts in.</summary>
    private async Task<Dictionary<int, (decimal Approved, decimal Pending)>> UsageAsync(int employeeId, int year, int? exceptRequestId, CancellationToken ct)
    {
        var first = new DateOnly(year, 1, 1);
        var last = new DateOnly(year, 12, 31);
        var rows = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.EmployeeId == employeeId && l.FromDate >= first && l.FromDate <= last && l.Id != exceptRequestId
                        && (l.Status == LeaveStatus.Approved || l.Status == LeaveStatus.Pending))
            .Select(l => new { l.LeaveTypeId, l.Status, l.TotalDays })
            .ToListAsync(ct);

        return rows.GroupBy(r => r.LeaveTypeId).ToDictionary(
            g => g.Key,
            g => (g.Where(x => x.Status == LeaveStatus.Approved).Sum(x => x.TotalDays),
                  g.Where(x => x.Status == LeaveStatus.Pending).Sum(x => x.TotalDays)));
    }

    /// <summary>
    /// Overlap means sharing a working day. Two half days on the same date do not clash when they are different halves.
    /// </summary>
    private async Task EnsureNoOverlapAsync(int employeeId, ApplyLeaveRequest request, IReadOnlySet<DateOnly> holidays, CancellationToken ct)
    {
        var existing = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.EmployeeId == employeeId && (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Approved)
                        && l.FromDate <= request.ToDate && l.ToDate >= request.FromDate)
            .ToListAsync(ct);

        foreach (var other in existing)
        {
            var start = other.FromDate > request.FromDate ? other.FromDate : request.FromDate;
            var end = other.ToDate < request.ToDate ? other.ToDate : request.ToDate;
            if (LeaveDayCalculator.CountWorkingDays(start, end, holidays) == 0)
                continue; // they only meet on a weekend or holiday

            var differentHalves = request.IsHalfDay && other.IsHalfDay && other.FromDate == request.FromDate
                && other.HalfDaySession != request.HalfDaySession;
            if (!differentHalves)
                throw new BusinessRuleException("You already have a pending or approved leave that overlaps these dates.", "leave_overlap");
        }
    }

    /// <summary>HR is told about a request; when the applicant is HR themselves their own approver is another HR or an Admin.</summary>
    private async Task NotifyHrAsync(Employee applicant, NotificationType type, string title, string message, CancellationToken ct)
    {
        await notifier.AddForHrAsync(type, title, message, "/hr/leaves", exceptEmployeeId: applicant.Id, ct: ct);
        if (caller.IsInRole(Roles.HR))
            await notifier.AddForAdminsAsync(type, title, message, "/hr/leaves", ct);
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("This request was just updated by someone else. Please refresh and try again.");
        }
    }

    private int ValidYear(int? year)
    {
        var y = year ?? Today.Year;
        if (y is < 2000 or > 2100)
            throw new ValidationAppException("year", "Enter a year between 2000 and 2100.");
        return y;
    }
}
