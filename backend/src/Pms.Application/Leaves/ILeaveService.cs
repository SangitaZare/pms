using Pms.Application.Employees;

namespace Pms.Application.Leaves;

public interface ILeaveService
{
    // Leave types
    /// <summary>Active types for the apply form; Admin also needs the inactive ones to edit them.</summary>
    Task<IReadOnlyList<LeaveTypeDto>> GetTypesAsync(bool includeInactive, CancellationToken ct = default);
    Task<LeaveTypeDto> UpdateTypeAsync(int id, UpdateLeaveTypeRequest request, CancellationToken ct = default);

    // The signed-in employee's own leave
    Task<LeaveBalancesDto> GetBalanceAsync(int? year, CancellationToken ct = default);
    Task<LeaveCalculationDto> CalculateAsync(CalculateLeaveRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<LeaveRequestDto>> GetMyAsync(int? year, CancellationToken ct = default);
    Task<LeaveRequestDto> ApplyAsync(ApplyLeaveRequest request, CancellationToken ct = default);

    /// <summary>Own request, while it is still pending.</summary>
    Task<LeaveRequestDto> CancelAsync(int id, CancellationToken ct = default);

    // HR and Admin
    /// <summary>Approved leave overlapping a date range, soonest first.</summary>
    Task<IReadOnlyList<OnLeaveDto>> GetOnLeaveAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Pending requests list oldest first so the longest-waiting is decided first; other filters list newest first.</summary>
    Task<PagedResult<LeaveRequestDto>> ListAsync(LeaveListQuery query, CancellationToken ct = default);
    Task<LeaveRequestDto> ApproveAsync(int id, string? comment, CancellationToken ct = default);
    Task<LeaveRequestDto> RejectAsync(int id, string comment, CancellationToken ct = default);

    /// <summary>Cancels approved leave that has not started yet. The days return to the balance.</summary>
    Task<LeaveRequestDto> RevokeAsync(int id, string? comment, CancellationToken ct = default);
}
