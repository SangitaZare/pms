using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

public class LeaveType : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    /// <summary>Null means no limit (Unpaid Leave).</summary>
    public decimal? AnnualQuota { get; set; }
    public bool IsPaid { get; set; }
    public bool AllowHalfDay { get; set; }
    public int MaxBackDays { get; set; }
    public bool IsActive { get; set; } = true;
}

public class LeaveRequest : BaseEntity
{
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public int LeaveTypeId { get; set; }
    public LeaveType? LeaveType { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public bool IsHalfDay { get; set; }
    public HalfDaySession? HalfDaySession { get; set; }
    public decimal TotalDays { get; set; }
    public string Reason { get; set; } = string.Empty;
    public LeaveStatus Status { get; set; } = LeaveStatus.Pending;
    public DateTime AppliedAtUtc { get; set; }
    public int? ReviewedByEmployeeId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewComment { get; set; }

    /// <summary>Concurrency token: two reviewers deciding the same request cannot both succeed.</summary>
    public byte[] RowVersion { get; set; } = [];
}
