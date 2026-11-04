using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Attendance;

/// <summary>
/// Employees asking for their own days to be corrected, and HR deciding. Lives with the attendance service because approving
/// applies the same correction HR can make directly, and the day and the request must change in one save.
/// </summary>
public partial class AttendanceService
{
    private const string RequestConflictMessage = "This request was just updated by someone else. Please refresh and try again.";

    // ---------- employee ----------

    public async Task<CorrectionRequestDto> CreateAsync(CreateCorrectionRequest request, CancellationToken ct = default)
    {
        var employee = await RequireActiveEmployeeAsync(ct);

        // A day that should already have closed becomes Missed Checkout first, so it can be asked about like any other.
        await CloseStaleAsync(employee.Id, ct);

        var record = await db.AttendanceRecords.Include(r => r.Breaks)
            .SingleOrDefaultAsync(r => r.Id == request.AttendanceRecordId, ct) ?? throw new NotFoundException("Attendance record not found.");
        if (record.EmployeeId != employee.Id)
            throw new ForbiddenException("You can ask for a correction only on your own attendance.");
        if (record.Status == AttendanceStatus.InProgress)
            throw new BusinessRuleException("Today's attendance is still running. You can ask for a correction after you check out.", "day_in_progress");
        if (Today.DayNumber - record.WorkDate.DayNumber > ICorrectionRequestService.MaxDaysBack)
            throw new BusinessRuleException(
                $"You can ask for a correction only for the last {ICorrectionRequestService.MaxDaysBack} days. Please ask HR to correct older days.", "too_old");

        var checkIn = request.CheckIn.UtcDateTime;
        var checkOut = request.CheckOut.UtcDateTime;
        if (IstTime.ToIstDate(checkIn) != record.WorkDate)
            throw new ValidationAppException("checkIn", $"Check-in must be on {DisplayText.Date(record.WorkDate)}.");
        if (checkOut <= checkIn)
            throw new ValidationAppException("checkOut", "Check-out must be after check-in.");
        if (checkOut > Now.AddMinutes(1))
            throw new ValidationAppException("checkOut", "Check-out cannot be in the future.");
        if (!BreaksFit(record, checkIn, checkOut))
            throw new ValidationAppException("checkOut", "Your recorded breaks must fall between check-in and check-out. Ask HR to correct the breaks as well.");

        if (record.CheckOutUtc is { } recordedOut && ToMinute(checkIn) == ToMinute(record.CheckInUtc) && ToMinute(checkOut) == ToMinute(recordedOut))
            throw new BusinessRuleException("Those are the times already recorded for this day.", "no_changes");

        var pending = db.CorrectionRequests.Where(r => r.EmployeeId == employee.Id && r.Status == CorrectionRequestStatus.Pending);
        if (await pending.AnyAsync(r => r.AttendanceRecordId == record.Id, ct))
            throw new BusinessRuleException("You already have a request waiting for this day.", "request_pending");
        if (await pending.CountAsync(ct) >= ICorrectionRequestService.MaxPending)
            throw new BusinessRuleException(
                $"You already have {ICorrectionRequestService.MaxPending} requests waiting. Wait for HR to decide or cancel one first.", "too_many_pending");

        var created = new CorrectionRequest
        {
            EmployeeId = employee.Id,
            AttendanceRecordId = record.Id,
            WorkDate = record.WorkDate,
            OriginalCheckInUtc = record.CheckInUtc,
            OriginalCheckOutUtc = record.CheckOutUtc,
            RequestedCheckInUtc = checkIn,
            RequestedCheckOutUtc = checkOut,
            Reason = request.Reason.Trim()
        };
        db.CorrectionRequests.Add(created);

        // HR is told; when the person asking is HR themselves, their approver is another HR or an Admin.
        var message = $"{employee.FullName} asked to correct their attendance on {DisplayText.Date(record.WorkDate)}";
        await notifier.AddForHrAsync(NotificationType.CorrectionRequested, "Correction request", message, "/hr/corrections", exceptEmployeeId: employee.Id, ct: ct);
        if (caller.IsInRole(Roles.HR))
            await notifier.AddForAdminsAsync(NotificationType.CorrectionRequested, "Correction request", message, "/hr/corrections", ct);

        await SaveRequestAsync(ct);
        log.LogInformation("Correction request {RequestId} for {Date} made by employee {EmployeeId}", created.Id, record.WorkDate, employee.Id);
        return await RequestDtoAsync(created.Id, ct);
    }

    public async Task<IReadOnlyList<CorrectionRequestDto>> GetMineAsync(CancellationToken ct = default)
    {
        var rows = await CorrectionRows().Where(x => x.Request.EmployeeId == caller.EmployeeId)
            .OrderByDescending(x => x.Request.CreatedAtUtc).ThenByDescending(x => x.Request.Id).Take(50).ToListAsync(ct);
        return await ToDtosAsync(rows, ct);
    }

    public async Task<CorrectionRequestDto> CancelAsync(int id, CancellationToken ct = default)
    {
        var request = await db.CorrectionRequests.SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException("Correction request not found.");
        if (request.EmployeeId != caller.EmployeeId)
            throw new ForbiddenException("You can cancel only your own requests.");
        if (request.Status != CorrectionRequestStatus.Pending)
            throw new BusinessRuleException("Only a pending request can be cancelled.", "not_pending");

        request.Status = CorrectionRequestStatus.Cancelled;
        await SaveRequestAsync(ct);
        log.LogInformation("Correction request {RequestId} cancelled by employee {EmployeeId}", id, caller.EmployeeId);
        return await RequestDtoAsync(id, ct);
    }

    // ---------- HR and Admin ----------

    public async Task<PagedResult<CorrectionRequestDto>> ListAsync(CorrectionRequestListQuery query, CancellationToken ct = default)
    {
        var rows = CorrectionRows();
        if (query.Status is { } status)
            rows = rows.Where(x => x.Request.Status == status);

        var total = await rows.CountAsync(ct);

        // A queue is worked oldest first; everything else reads newest first.
        var ordered = query.Status == CorrectionRequestStatus.Pending
            ? rows.OrderBy(x => x.Request.CreatedAtUtc).ThenBy(x => x.Request.Id)
            : rows.OrderByDescending(x => x.Request.CreatedAtUtc).ThenByDescending(x => x.Request.Id);
        var page = await ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        return new PagedResult<CorrectionRequestDto>(await ToDtosAsync(page, ct), total, query.Page, query.PageSize);
    }

    public async Task<CorrectionRequestDto> ApproveAsync(int id, string? comment, CancellationToken ct = default)
    {
        var request = await LoadForDecisionAsync(id, "approve", ct);
        if (request.Status != CorrectionRequestStatus.Pending)
            throw new BusinessRuleException("Only a pending request can be approved.", "not_pending");

        await CloseStaleAsync(request.EmployeeId, ct);
        var record = await db.AttendanceRecords.Include(r => r.Breaks)
            .SingleOrDefaultAsync(r => r.Id == request.AttendanceRecordId, ct) ?? throw new NotFoundException("Attendance record not found.");
        if (record.Status == AttendanceStatus.InProgress)
            throw new BusinessRuleException("This day is still running. Decide after the employee checks out.", "day_in_progress");

        // Breaks stay as recorded, so the requested times have to contain them.
        if (!BreaksFit(record, request.RequestedCheckInUtc, request.RequestedCheckOutUtc))
            throw new BusinessRuleException(
                "The requested times do not fit around the recorded breaks. Reject the request and correct the day directly.", "breaks_outside_times");

        var settings = await settingsProvider.GetAsync(ct);
        var facts = (await DayContext.LoadAsync(db, record.WorkDate, record.WorkDate, [record.EmployeeId], ct)).For(record.EmployeeId, record.WorkDate);
        var breaks = record.Breaks.Where(b => b.EndUtc is not null).Select(b => (b.BreakType, b.StartUtc, b.EndUtc!.Value)).ToList();

        var change = ApplyCorrection(record, request.RequestedCheckInUtc, request.RequestedCheckOutUtc, breaks,
            $"Employee request: {request.Reason}", settings, facts);
        if (change is null)
        {
            db.ChangeTracker.Clear();
            throw new BusinessRuleException("The day already has these times. Reject the request instead.", "no_changes");
        }

        var text = NormalizeComment(comment);
        Decide(request, CorrectionRequestStatus.Approved, text);
        notifier.Add(request.EmployeeId, NotificationType.CorrectionApproved, "Correction approved",
            $"Your correction request for {DisplayText.Date(request.WorkDate)} was approved" + (text is null ? string.Empty : $": {text}"), "/attendance");

        await SaveRequestAsync(ct);
        log.LogInformation("Correction request {RequestId} approved by {CallerEmployeeId}", id, caller.EmployeeId);
        return await RequestDtoAsync(id, ct);
    }

    public async Task<CorrectionRequestDto> RejectAsync(int id, string comment, CancellationToken ct = default)
    {
        var text = NormalizeComment(comment);
        if (text is null || text.Length < 3)
            throw new ValidationAppException("comment", "A comment is required when rejecting a request.");

        var request = await LoadForDecisionAsync(id, "reject", ct);
        if (request.Status != CorrectionRequestStatus.Pending)
            throw new BusinessRuleException("Only a pending request can be rejected.", "not_pending");

        Decide(request, CorrectionRequestStatus.Rejected, text);
        notifier.Add(request.EmployeeId, NotificationType.CorrectionRejected, "Correction rejected",
            $"Your correction request for {DisplayText.Date(request.WorkDate)} was rejected: {text}", "/attendance");

        await SaveRequestAsync(ct);
        log.LogInformation("Correction request {RequestId} rejected by {CallerEmployeeId}", id, caller.EmployeeId);
        return await RequestDtoAsync(id, ct);
    }

    // ---------- helpers ----------

    private async Task<CorrectionRequest> LoadForDecisionAsync(int id, string verb, CancellationToken ct)
    {
        var request = await db.CorrectionRequests.SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException("Correction request not found.");

        // Nobody decides their own request; another HR or an Admin does.
        if (request.EmployeeId == caller.EmployeeId)
            throw new ForbiddenException($"You cannot {verb} your own request. Another HR or an Admin must.", "own_request");
        return request;
    }

    private void Decide(CorrectionRequest request, CorrectionRequestStatus status, string? comment)
    {
        request.Status = status;
        request.ReviewedByEmployeeId = caller.EmployeeId;
        request.ReviewedAtUtc = Now;
        request.ReviewComment = comment;
    }

    private static string? NormalizeComment(string? comment) =>
        string.IsNullOrWhiteSpace(comment) ? null : EmployeeText.Squash(comment);

    /// <summary>Breaks are kept as recorded, so every finished one must sit between the requested times.</summary>
    private static bool BreaksFit(AttendanceRecord record, DateTime checkIn, DateTime checkOut) =>
        record.Breaks.Where(b => b.EndUtc is not null).All(b => b.StartUtc >= checkIn && b.EndUtc <= checkOut);

    private static DateTime ToMinute(DateTime utc) => new(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);

    private async Task SaveRequestAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw new ConflictException(RequestConflictMessage);
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex, "IX_CorrectionRequests_AttendanceRecordId"))
        {
            db.ChangeTracker.Clear();
            throw new BusinessRuleException("You already have a request waiting for this day.", "request_pending");
        }
    }

    /// <summary>Built with property initializers (not a constructor) so the queries can still filter and sort on its members.</summary>
    private sealed class CorrectionRow
    {
        public required CorrectionRequest Request { get; init; }
        public required string Code { get; init; }
        public required string First { get; init; }
        public required string Last { get; init; }
        public required AttendanceStatus RecordStatus { get; init; }
    }

    private IQueryable<CorrectionRow> CorrectionRows() =>
        from r in db.CorrectionRequests.AsNoTracking()
        join e in db.Employees on r.EmployeeId equals e.Id
        join a in db.AttendanceRecords on r.AttendanceRecordId equals a.Id
        select new CorrectionRow { Request = r, Code = e.EmployeeCode, First = e.FirstName, Last = e.LastName, RecordStatus = a.Status };

    private async Task<CorrectionRequestDto> RequestDtoAsync(int id, CancellationToken ct) =>
        (await ToDtosAsync([await CorrectionRows().SingleAsync(x => x.Request.Id == id, ct)], ct))[0];

    /// <summary>The reviewers' names come from one extra query for the whole page.</summary>
    private async Task<List<CorrectionRequestDto>> ToDtosAsync(IReadOnlyCollection<CorrectionRow> rows, CancellationToken ct)
    {
        var reviewerIds = rows.Select(x => x.Request.ReviewedByEmployeeId).OfType<int>().Distinct().ToList();
        var names = reviewerIds.Count == 0
            ? []
            : await db.Employees.AsNoTracking().Where(e => reviewerIds.Contains(e.Id))
                .Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName }).ToDictionaryAsync(e => e.Id, e => e.Name, ct);

        return rows.Select(x => new CorrectionRequestDto(
            x.Request.Id, x.Request.EmployeeId, x.Code, $"{x.First} {x.Last}", x.Request.AttendanceRecordId, x.Request.WorkDate,
            x.Request.OriginalCheckInUtc, x.Request.OriginalCheckOutUtc, x.Request.RequestedCheckInUtc, x.Request.RequestedCheckOutUtc,
            x.Request.Reason, x.Request.Status, x.RecordStatus,
            x.Request.ReviewedByEmployeeId is { } reviewer ? names.GetValueOrDefault(reviewer) : null,
            x.Request.ReviewedAtUtc, x.Request.ReviewComment, x.Request.CreatedAtUtc)).ToList();
    }
}
