// Types mirror the backend DTOs exactly. Enums travel as strings; instants are UTC ISO strings; dates are "YYYY-MM-DD".

export type Role = 'Admin' | 'HR' | 'Employee';

export type AttendanceStatus =
  | 'InProgress' | 'FullDay' | 'ShortDay' | 'HalfDay' | 'Absent' | 'OnLeave'
  | 'HolidayWeekend' | 'ExtraDay' | 'MissedCheckout';
export type DayState = 'NotCheckedIn' | 'Working' | 'OnBreak' | 'CheckedOut' | 'MissedCheckout';
export type LiveState = 'NotCheckedIn' | 'Working' | 'OnBreak' | 'CheckedOut' | 'OnLeave' | 'MissedCheckout' | 'NonWorkingDay';
export type BreakType = 'Lunch' | 'Tea' | 'Personal';
export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';
export type HalfDaySession = 'FirstHalf' | 'SecondHalf';
export type CalendarItemKind = 'Holiday' | 'Event' | 'Leave' | 'Birthday' | 'Anniversary';
export type CalendarEventType = 'Holiday' | 'Event';
export type NotificationType =
  | 'LeaveApplied' | 'LeaveApproved' | 'LeaveRejected' | 'LeaveCancelledByEmployee'
  | 'LeaveCancelledByHr' | 'AttendanceCorrected' | 'MissedCheckout' | 'CalendarItemAdded' | 'Announcement'
  | 'CorrectionRequested' | 'CorrectionApproved' | 'CorrectionRejected';

export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number; }

// ---- auth ----
export interface CurrentUser {
  employeeId: number; employeeCode: string; email: string; firstName: string; lastName: string; fullName: string;
  role: Role; department: string; designation: string; mustChangePassword: boolean;
  mobile: string; dateOfBirth: string; dateOfJoining: string; photoVersion?: number | null;
}
export interface AuthResponse {
  accessToken: string; accessTokenExpiresAtUtc: string; refreshToken: string; refreshTokenExpiresAtUtc: string; user: CurrentUser;
}
export interface ChangePasswordRequest { currentPassword: string; newPassword: string; confirmPassword: string; }

// ---- employees ----
export interface Department { id: number; name: string; }
export interface Employee {
  id: number; employeeCode: string; firstName: string; lastName: string; fullName: string; email: string; mobile: string;
  departmentId: number; department: string; designation: string; dateOfJoining: string; dateOfBirth: string;
  role: Role; isActive: boolean; isLocked: boolean; mustChangePassword: boolean; photoVersion?: number | null;
}
export interface SaveEmployeeRequest {
  firstName: string; lastName: string; email: string; mobile: string; departmentId: number; designation: string;
  dateOfJoining: string; dateOfBirth: string; role: Role;
}
export interface CreateEmployeeResponse { employee: Employee; temporaryPassword: string; }
export interface ResetPasswordResponse { temporaryPassword: string; }

// ---- attendance ----
export interface BreakItem {
  id: number; type: BreakType; startUtc: string; endUtc: string | null; minutes: number;
  limitMinutes: number | null; exceededLimit: boolean; isRunning: boolean;
}
export interface TodayAttendance {
  date: string; serverNowUtc: string; state: DayState; status: AttendanceStatus | null;
  isNonWorkingDay: boolean; onLeaveToday: boolean; hasHalfDayLeave: boolean;
  recordId: number | null; checkInUtc: string | null; checkOutUtc: string | null;
  workedSeconds: number; workedMinutes: number; breakMinutes: number; requiredMinutes: number; remainingMinutes: number;
  expectedLeaveTimeUtc: string | null; projectedStatus: AttendanceStatus | null; breaks: BreakItem[];
  /** Checked in after the late-arrival time. */
  isLate: boolean;
}
export interface AttendanceDay {
  date: string; recordId: number | null; checkInUtc: string | null; checkOutUtc: string | null;
  breakMinutes: number | null; workedMinutes: number | null; status: AttendanceStatus; isCorrected: boolean; breakLimitExceeded: boolean; isLate: boolean;
}
export interface Timesheet {
  month: string; rows: AttendanceDay[];
  summary: { fullDays: number; shortDays: number; halfDays: number; absentDays: number; leaveDays: number; extraDays: number; missedCheckouts: number; totalWorkedMinutes: number; lateDays: number };
}
export interface LiveRow {
  employeeId: number; employeeCode: string; employeeName: string; department: string; checkInUtc: string | null;
  state: LiveState; workedMinutes: number; breakMinutes: number;
}
export interface LiveSummary { activeEmployees: number; checkedIn: number; onBreak: number; onLeave: number; notCheckedIn: number; isNonWorkingDay: boolean; }
export interface LiveAttendance { asOfUtc: string; summary: LiveSummary; rows: LiveRow[]; }
export interface AttendanceReportRow {
  recordId: number | null; employeeId: number; employeeCode: string; employeeName: string; date: string;
  checkInUtc: string | null; checkOutUtc: string | null; breakMinutes: number | null; workedMinutes: number | null;
  status: AttendanceStatus; isCorrected: boolean; breakLimitExceeded: boolean; isLate: boolean;
}
export interface LateSummaryRow { employeeId: number; employeeCode: string; employeeName: string; department: string; daysWorked: number; lateDays: number; }
/** lateAfterMinutes is the current cut-off in minutes after midnight (IST); 1440 means late marks are off. */
export interface LateSummary { month: string; lateAfterMinutes: number; rows: LateSummaryRow[]; }
export interface AttendanceDetail {
  recordId: number; employeeId: number; employeeCode: string; employeeName: string; date: string;
  checkInUtc: string; checkOutUtc: string | null; workedMinutes: number; breakMinutes: number; status: AttendanceStatus;
  isCorrected: boolean; breaks: BreakItem[];
  corrections: { id: number; correctedBy: string; correctedAtUtc: string; reason: string; oldValues: unknown; newValues: unknown }[];
}
export interface CorrectAttendanceRequest {
  checkIn: string; checkOut: string; breaks: { type: BreakType; start: string; end: string }[]; reason: string;
}
export interface WeekDay { date: string; workedMinutes: number; targetMinutes: number; status: AttendanceStatus | null; isToday: boolean; isFuture: boolean; }
export interface WeekSummary { from: string; to: string; days: WeekDay[]; workedMinutes: number; targetMinutes: number; }

// ---- leaves ----
export interface LeaveType { id: number; name: string; code: string; annualQuota: number | null; isPaid: boolean; allowHalfDay: boolean; maxBackDays: number; isActive: boolean; }
export interface LeaveBalance {
  leaveTypeId: number; leaveType: string; code: string; quota: number | null; used: number; pending: number;
  available: number | null; isPaid: boolean; allowHalfDay: boolean;
}
export interface LeaveCalculation {
  from: string; to: string; isHalfDay: boolean; workingDays: number; skippedDays: number;
  availableBefore: number | null; availableAfter: number | null; exceedsBalance: boolean; exceedsMaxDays: boolean;
}
export interface ApplyLeaveRequest {
  leaveTypeId: number; fromDate: string; toDate: string; isHalfDay: boolean; halfDaySession: HalfDaySession | null; reason: string;
}
export interface LeaveRequest {
  id: number; employeeId: number; employeeCode: string; employeeName: string; leaveTypeId: number; leaveType: string;
  fromDate: string; toDate: string; isHalfDay: boolean; halfDaySession: HalfDaySession | null; totalDays: number;
  reason: string; status: LeaveStatus; appliedAtUtc: string; reviewedBy: string | null; reviewedAtUtc: string | null;
  reviewComment: string | null; canCancel: boolean; canRevoke: boolean;
}
export interface OnLeave { employeeId: number; employeeName: string; leaveType: string; from: string; to: string; isHalfDay: boolean; }

// ---- calendar ----
export interface CalendarItem {
  kind: CalendarItemKind; id: number | null; title: string; start: string; end: string; subtitle: string | null;
  description: string | null; employeeId: number | null; isMine: boolean;
}
export interface CalendarEvent {
  id: number; title: string; type: CalendarEventType; startDate: string; endDate: string; description: string | null;
  createdBy: string; createdAtUtc: string; datesLocked: boolean;
}
export interface SaveCalendarEventRequest { title: string; type: CalendarEventType; startDate: string; endDate: string; description: string | null; }

// ---- correction requests ----
export type CorrectionRequestStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';
export interface CorrectionRequest {
  id: number; employeeId: number; employeeCode: string; employeeName: string; attendanceRecordId: number; workDate: string;
  originalCheckInUtc: string; originalCheckOutUtc: string | null; requestedCheckInUtc: string; requestedCheckOutUtc: string;
  reason: string; status: CorrectionRequestStatus; recordStatus: AttendanceStatus;
  reviewedBy: string | null; reviewedAtUtc: string | null; reviewComment: string | null; createdAtUtc: string;
}
export interface CreateCorrectionRequest { attendanceRecordId: number; checkIn: string; checkOut: string; reason: string; }

// ---- announcements ----
export interface Announcement {
  id: number; title: string; body: string; isPinned: boolean; expiresOn: string | null; isExpired: boolean;
  createdBy: string; createdAtUtc: string; updatedAtUtc: string;
}
export interface SaveAnnouncementRequest { title: string; body: string; isPinned: boolean; expiresOn: string | null; }

// ---- notifications ----
export interface AppNotification { id: number; type: NotificationType; title: string; message: string; link: string | null; isRead: boolean; createdAtUtc: string; }

// ---- dashboards ----
export interface EmployeeDashboard {
  date: string; today: TodayAttendance; week: WeekSummary; leaveBalances: LeaveBalance[]; totalLeaveAvailable: number;
  pendingLeaveRequests: number; upcomingHolidays: CalendarItem[]; recentLeaveRequests: LeaveRequest[];
}
export interface HrDashboard {
  date: string; asOfUtc: string;
  tiles: { activeEmployees: number; checkedIn: number; onBreak: number; onLeave: number; notCheckedIn: number; pendingLeaveRequests: number; isNonWorkingDay: boolean };
  liveAttendance: LiveRow[]; pendingRequests: LeaveRequest[]; onLeaveToday: OnLeave[]; onLeaveThisWeek: OnLeave[];
  upcomingHolidays: CalendarItem[]; upcomingBirthdays: CalendarItem[]; upcomingAnniversaries: CalendarItem[];
  myToday: TodayAttendance | null;
}

// ---- settings ----
export interface WorkSettings {
  requiredWorkMinutes: number; shortDayMinutes: number; halfDayMinutes: number; lunchLimitMinutes: number; teaLimitMinutes: number;
  /** The time of day after which a check-in is late, in minutes after midnight (IST). 1440 turns late marks off. */
  lateAfterMinutes: number;
}
