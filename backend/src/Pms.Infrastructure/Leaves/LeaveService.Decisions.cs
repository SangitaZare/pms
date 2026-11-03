using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Application.Leaves;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Infrastructure.Leaves;

public partial class LeaveService
{
    public async Task<PagedResult<LeaveRequestDto>> ListAsync(LeaveListQuery query, CancellationToken ct = default)
    {
        var rows = Rows();
        if (query.Status is { } status)
            rows = rows.Where(r => r.Request.Status == status);
        if (query.EmployeeId is { } employeeId)
            rows = rows.Where(r => r.Request.EmployeeId == employeeId);

        var total = await rows.CountAsync(ct);

        // The queue of pending requests is worked oldest first; every other view reads newest first.
        var ordered = query.Status == LeaveStatus.Pending
            ? rows.OrderBy(r => r.Request.AppliedAtUtc).ThenBy(r => r.Request.Id)
            : rows.OrderByDescending(r => r.Request.AppliedAtUtc).ThenByDescending(r => r.Request.Id);

        var page = await ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        return new PagedResult<LeaveRequestDto>(page.Select(ToDto).ToList(), total, query.Page, query.PageSize);
    }

    public async Task<IReadOnlyList<OnLeaveDto>> GetOnLeaveAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var rows = await Rows()
            .Where(r => r.Request.Status == LeaveStatus.Approved && r.Request.FromDate <= to && r.Request.ToDate >= from)
            .OrderBy(r => r.Request.FromDate).ThenBy(r => r.EmployeeFirst).ThenBy(r => r.EmployeeLast)
            .ToListAsync(ct);

        return rows.Select(r => new OnLeaveDto(r.Request.EmployeeId, $"{r.EmployeeFirst} {r.EmployeeLast}", r.LeaveType,
            r.Request.FromDate, r.Request.ToDate, r.Request.IsHalfDay)).ToList();
    }

    public async Task<LeaveRequestDto> ApproveAsync(int id, string? comment, CancellationToken ct = default)
    {
        var leave = await LoadForDecisionAsync(id, "approve", ct);
        if (leave.Status != LeaveStatus.Pending)
            throw new BusinessRuleException("Only a pending request can be approved.", "not_pending");

        // Holidays can be added after someone applies, so the days are counted again against today's calendar.
        var holidays = await HolidaysAsync(leave.FromDate, leave.ToDate, ct);
        var days = LeaveDayCalculator.CountWorkingDays(leave.FromDate, leave.ToDate, holidays, leave.IsHalfDay);
        if (days == 0)
            throw new BusinessRuleException("Every day in this request is now a weekend or holiday. Reject it instead.", "no_working_days");

        var type = leave.LeaveType!;
        if (IsLimited(type))
        {
            // Other pending requests were already set aside when they were made, so only approved days count against this one.
            var usage = await UsageAsync(leave.EmployeeId, leave.FromDate.Year, exceptRequestId: leave.Id, ct);
            usage.TryGetValue(type.Id, out var u);
            if (u.Approved + days > type.AnnualQuota!.Value)
                throw new BusinessRuleException(
                    $"Approving this would exceed the employee's {type.Name} quota of {DisplayText.Days(type.AnnualQuota.Value)}.", "insufficient_balance");
        }

        leave.TotalDays = days;
        Decide(leave, LeaveStatus.Approved, Normalize(comment));
        notifier.Add(leave.EmployeeId, NotificationType.LeaveApproved, "Leave approved",
            $"Your {type.Name} for {DisplayText.DateRange(leave.FromDate, leave.ToDate)} was approved", "/leaves");

        await SaveAsync(ct);
        log.LogInformation("Leave {LeaveId} approved by {CallerEmployeeId}", id, caller.EmployeeId);
        return ToDto(await Rows().SingleAsync(r => r.Request.Id == id, ct));
    }

    public async Task<LeaveRequestDto> RejectAsync(int id, string comment, CancellationToken ct = default)
    {
        var text = Normalize(comment);
        if (text is null || text.Length < 3)
            throw new ValidationAppException("comment", "A comment is required when rejecting a request.");

        var leave = await LoadForDecisionAsync(id, "reject", ct);
        if (leave.Status != LeaveStatus.Pending)
            throw new BusinessRuleException("Only a pending request can be rejected.", "not_pending");

        Decide(leave, LeaveStatus.Rejected, text);
        notifier.Add(leave.EmployeeId, NotificationType.LeaveRejected, "Leave rejected",
            $"Your leave for {DisplayText.DateRange(leave.FromDate, leave.ToDate)} was rejected: {text}", "/leaves");

        await SaveAsync(ct);
        log.LogInformation("Leave {LeaveId} rejected by {CallerEmployeeId}", id, caller.EmployeeId);
        return ToDto(await Rows().SingleAsync(r => r.Request.Id == id, ct));
    }

    public async Task<LeaveRequestDto> RevokeAsync(int id, string? comment, CancellationToken ct = default)
    {
        var leave = await LoadForDecisionAsync(id, "revoke", ct);
        if (leave.Status != LeaveStatus.Approved)
            throw new BusinessRuleException("Only approved leave can be revoked.", "not_approved");
        if (leave.FromDate <= Today)
            throw new BusinessRuleException("Only leave that has not started yet can be revoked.", "leave_started");

        var text = Normalize(comment);
        Decide(leave, LeaveStatus.Cancelled, text);
        notifier.Add(leave.EmployeeId, NotificationType.LeaveCancelledByHr, "Leave cancelled",
            $"Your approved leave for {DisplayText.DateRange(leave.FromDate, leave.ToDate)} was cancelled by HR" + (text is null ? string.Empty : $": {text}"), "/leaves");

        await SaveAsync(ct);
        log.LogInformation("Leave {LeaveId} revoked by {CallerEmployeeId}", id, caller.EmployeeId);
        return ToDto(await Rows().SingleAsync(r => r.Request.Id == id, ct));
    }

    private async Task<LeaveRequest> LoadForDecisionAsync(int id, string verb, CancellationToken ct)
    {
        var leave = await db.LeaveRequests.Include(l => l.LeaveType).Include(l => l.Employee)
            .SingleOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Leave request not found.");

        // HR never decides their own leave; another HR or an Admin does.
        if (leave.EmployeeId == caller.EmployeeId)
            throw new ForbiddenException($"You cannot {verb} your own leave. Another HR or an Admin must.", "own_leave");
        return leave;
    }

    private void Decide(LeaveRequest leave, LeaveStatus status, string? comment)
    {
        leave.Status = status;
        leave.ReviewedByEmployeeId = caller.EmployeeId;
        leave.ReviewedAtUtc = Now;
        leave.ReviewComment = comment;
    }

    private static string? Normalize(string? comment) =>
        string.IsNullOrWhiteSpace(comment) ? null : EmployeeText.Squash(comment);
}
