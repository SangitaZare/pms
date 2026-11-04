using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

public class AttendanceRecord : BaseEntity
{
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    /// <summary>The IST calendar date this record belongs to.</summary>
    public DateOnly WorkDate { get; set; }
    public DateTime CheckInUtc { get; set; }
    public DateTime? CheckOutUtc { get; set; }
    public int WorkedMinutes { get; set; }
    public int BreakMinutes { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.InProgress;
    public bool IsCorrected { get; set; }

    /// <summary>Checked in after the late-arrival time. Decided at check-in (and again if HR correct the check-in), so changing the setting later does not rewrite history.</summary>
    public bool IsLate { get; set; }
    public List<AttendanceBreak> Breaks { get; set; } = [];

    /// <summary>Concurrency token: two requests changing the same day (double click, two tabs) cannot both succeed.</summary>
    public byte[] RowVersion { get; set; } = [];
}

public class AttendanceBreak : BaseEntity
{
    public int AttendanceRecordId { get; set; }
    public AttendanceRecord? AttendanceRecord { get; set; }
    public BreakType BreakType { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime? EndUtc { get; set; }
    public int Minutes { get; set; }
    public bool ExceededLimit { get; set; }
}

public class AttendanceCorrection : BaseEntity
{
    public int AttendanceRecordId { get; set; }
    public AttendanceRecord? AttendanceRecord { get; set; }
    public int CorrectedByEmployeeId { get; set; }
    public string OldValues { get; set; } = string.Empty;
    public string NewValues { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTime CorrectedAtUtc { get; set; }
}

/// <summary>
/// An employee asking for one of their own days to be corrected. The original times are kept as they were when asked,
/// because approving changes the day. Breaks stay as recorded; only check-in and check-out are requested.
/// </summary>
public class CorrectionRequest : BaseEntity
{
    public int EmployeeId { get; set; }
    public int AttendanceRecordId { get; set; }
    public DateOnly WorkDate { get; set; }
    public DateTime OriginalCheckInUtc { get; set; }
    public DateTime? OriginalCheckOutUtc { get; set; }
    public DateTime RequestedCheckInUtc { get; set; }
    public DateTime RequestedCheckOutUtc { get; set; }
    public string Reason { get; set; } = string.Empty;
    public CorrectionRequestStatus Status { get; set; } = CorrectionRequestStatus.Pending;
    public int? ReviewedByEmployeeId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewComment { get; set; }

    /// <summary>Concurrency token: two reviewers, or a cancel at the same moment as a decision, cannot both succeed.</summary>
    public byte[] RowVersion { get; set; } = [];
}
