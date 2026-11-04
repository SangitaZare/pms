using Pms.Application.Employees;

namespace Pms.Application.Attendance;

public interface ICorrectionRequestService
{
    /// <summary>How far back a day can be corrected by request; older days need HR to correct them directly.</summary>
    const int MaxDaysBack = 30;

    /// <summary>How many requests one person can have waiting at once.</summary>
    const int MaxPending = 10;

    // Employee and HR, for their own days

    /// <summary>Asks for one of your own days to be corrected, and tells HR (and Admin, when you are HR).</summary>
    Task<CorrectionRequestDto> CreateAsync(CreateCorrectionRequest request, CancellationToken ct = default);

    /// <summary>Your own requests, newest first (the latest 50).</summary>
    Task<IReadOnlyList<CorrectionRequestDto>> GetMineAsync(CancellationToken ct = default);

    /// <summary>Withdraws your own request while it is still pending.</summary>
    Task<CorrectionRequestDto> CancelAsync(int id, CancellationToken ct = default);

    // HR and Admin

    Task<PagedResult<CorrectionRequestDto>> ListAsync(CorrectionRequestListQuery query, CancellationToken ct = default);

    /// <summary>Applies the requested times as a correction (same as HR correcting the day) and tells the employee. Never your own request.</summary>
    Task<CorrectionRequestDto> ApproveAsync(int id, string? comment, CancellationToken ct = default);

    /// <summary>Declines with a required comment and tells the employee. Never your own request.</summary>
    Task<CorrectionRequestDto> RejectAsync(int id, string comment, CancellationToken ct = default);
}
