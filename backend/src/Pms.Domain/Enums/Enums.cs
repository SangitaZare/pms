namespace Pms.Domain.Enums;

public enum AttendanceStatus
{
    InProgress = 0,
    FullDay = 1,
    ShortDay = 2,
    HalfDay = 3,
    Absent = 4,
    OnLeave = 5,
    HolidayWeekend = 6,
    ExtraDay = 7,
    MissedCheckout = 8
}

/// <summary>An employee's request for HR to correct a day. Only Pending can change: it is decided, or the employee cancels it.</summary>
public enum CorrectionRequestStatus { Pending = 0, Approved = 1, Rejected = 2, Cancelled = 3 }

public enum BreakType { Lunch = 1, Tea = 2, Personal = 3 }

public enum LeaveStatus { Pending = 0, Approved = 1, Rejected = 2, Cancelled = 3 }

public enum HalfDaySession { FirstHalf = 1, SecondHalf = 2 }

public enum CalendarEventType { Holiday = 1, Event = 2 }

public enum NotificationType
{
    LeaveApplied = 1,
    LeaveApproved = 2,
    LeaveRejected = 3,
    LeaveCancelledByEmployee = 4,
    LeaveCancelledByHr = 5,
    AttendanceCorrected = 6,
    MissedCheckout = 7,
    CalendarItemAdded = 8,
    Announcement = 9,
    CorrectionRequested = 10,
    CorrectionApproved = 11,
    CorrectionRejected = 12
}
