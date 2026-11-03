using Pms.Domain.Enums;

namespace Pms.Application.Leaves;

public record LeaveTypeDto(int Id, string Name, string Code, decimal? AnnualQuota, bool IsPaid, bool AllowHalfDay, int MaxBackDays, bool IsActive);

/// <summary>Admin changes quota and rules. A paid type needs a quota; an unpaid type has none (no limit).</summary>
public record UpdateLeaveTypeRequest(string Name, decimal? AnnualQuota, bool IsPaid, bool AllowHalfDay, int MaxBackDays, bool IsActive);

/// <summary>Available = Quota - Approved - Pending, for one calendar year. Quota and Available are null for a type with no limit.</summary>
public record LeaveBalanceDto(
    int LeaveTypeId,
    string LeaveType,
    string Code,
    decimal? Quota,
    decimal Used,
    decimal Pending,
    decimal? Available,
    bool IsPaid,
    bool AllowHalfDay);

public record LeaveBalancesDto(int Year, IReadOnlyList<LeaveBalanceDto> Balances);

/// <summary>Query for the live "2 working days, balance after: 8 of 12" line on the apply form.</summary>
public record CalculateLeaveRequest(DateOnly From, DateOnly To, bool HalfDay = false, int? LeaveTypeId = null);

public record LeaveCalculationDto(
    DateOnly From,
    DateOnly To,
    bool IsHalfDay,
    decimal WorkingDays,
    int SkippedDays,
    decimal? AvailableBefore,
    decimal? AvailableAfter,
    bool ExceedsBalance,
    bool ExceedsMaxDays);

public record ApplyLeaveRequest(
    int LeaveTypeId,
    DateOnly FromDate,
    DateOnly ToDate,
    bool IsHalfDay,
    HalfDaySession? HalfDaySession,
    string Reason);

/// <summary>Approve takes an optional comment; reject requires one.</summary>
public record ReviewLeaveRequest(string? Comment);

public record LeaveListQuery(LeaveStatus? Status = null, int? EmployeeId = null, int Page = 1, int PageSize = 20);

public record LeaveRequestDto(
    int Id,
    int EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    int LeaveTypeId,
    string LeaveType,
    DateOnly FromDate,
    DateOnly ToDate,
    bool IsHalfDay,
    HalfDaySession? HalfDaySession,
    decimal TotalDays,
    string Reason,
    LeaveStatus Status,
    DateTime AppliedAtUtc,
    string? ReviewedBy,
    DateTime? ReviewedAtUtc,
    string? ReviewComment,
    bool CanCancel,
    bool CanRevoke);

/// <summary>Someone away on approved leave, for "who's on leave today / this week".</summary>
public record OnLeaveDto(int EmployeeId, string EmployeeName, string LeaveType, DateOnly From, DateOnly To, bool IsHalfDay);
