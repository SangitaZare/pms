using Pms.Domain.Enums;

namespace Pms.Application.Attendance;

/// <summary>
/// Asks for a day to be corrected. Include the offset on every time (Z or +05:30). Breaks stay as recorded; only check-in and
/// check-out are requested, and both must be on the day's own date (IST).
/// </summary>
public record CreateCorrectionRequest(int AttendanceRecordId, DateTimeOffset CheckIn, DateTimeOffset CheckOut, string Reason);

/// <summary>Approve can carry an optional comment; reject needs one.</summary>
public record ReviewCorrectionRequest(string? Comment);

/// <summary>Status filters the list. Pending ones come oldest first (a queue); the rest newest first.</summary>
public record CorrectionRequestListQuery(CorrectionRequestStatus? Status = null, int Page = 1, int PageSize = 20);

/// <summary>
/// Original* are the times when the request was made; RecordStatus is what the day is now. ReviewedBy and the comment are empty until decided.
/// </summary>
public record CorrectionRequestDto(
    int Id,
    int EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    int AttendanceRecordId,
    DateOnly WorkDate,
    DateTime OriginalCheckInUtc,
    DateTime? OriginalCheckOutUtc,
    DateTime RequestedCheckInUtc,
    DateTime RequestedCheckOutUtc,
    string Reason,
    CorrectionRequestStatus Status,
    AttendanceStatus RecordStatus,
    string? ReviewedBy,
    DateTime? ReviewedAtUtc,
    string? ReviewComment,
    DateTime CreatedAtUtc);
