import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AttendanceDay, CorrectionRequest, Timesheet, TodayAttendance } from '../../core/api.models';
import { AttendanceService } from '../../core/attendance.service';
import { CorrectionRequestsService } from '../../core/correction-requests.service';
import { NotifyService } from '../../core/notify.service';
import { AttendanceComponent } from './attendance.page';
import { RequestCorrectionDialogComponent } from './request-correction-dialog.component';

const NOW = '2026-11-03T08:00:00.000Z';   // Tue 3 Nov 2026, 1:30 PM IST

const summary = { fullDays: 0, shortDays: 0, halfDays: 0, absentDays: 0, leaveDays: 0, extraDays: 0, missedCheckouts: 0, totalWorkedMinutes: 0, lateDays: 0 };
const today: TodayAttendance = {
  date: '2026-11-03', serverNowUtc: NOW, state: 'NotCheckedIn', status: null, isNonWorkingDay: false, onLeaveToday: false, hasHalfDayLeave: false,
  recordId: null, checkInUtc: null, checkOutUtc: null, workedSeconds: 0, workedMinutes: 0, breakMinutes: 0, requiredMinutes: 480, remainingMinutes: 480,
  expectedLeaveTimeUtc: null, projectedStatus: null, breaks: [], isLate: false
};

const day = (date: string, recordId: number | null, status: AttendanceDay['status'] = 'MissedCheckout'): AttendanceDay => ({
  date, recordId, checkInUtc: `${date}T04:00:00Z`, checkOutUtc: null, breakMinutes: null, workedMinutes: null, status, isCorrected: false, breakLimitExceeded: false, isLate: false
});

const request = (over: Partial<CorrectionRequest> = {}): CorrectionRequest => ({
  id: 1, employeeId: 14, employeeCode: 'EMP0014', employeeName: 'Rahul Patil', attendanceRecordId: 5, workDate: '2026-11-02',
  originalCheckInUtc: '2026-11-02T04:00:00Z', originalCheckOutUtc: null, requestedCheckInUtc: '2026-11-02T04:00:00Z', requestedCheckOutUtc: '2026-11-02T13:00:00Z',
  reason: 'Forgot to check out', status: 'Pending', recordStatus: 'MissedCheckout', reviewedBy: null, reviewedAtUtc: null, reviewComment: null,
  createdAtUtc: '2026-11-03T05:00:00Z', ...over
});

describe('AttendanceComponent correction requests', () => {
  const api = { today: vi.fn(), timesheet: vi.fn() };
  const corrections = { mine: vi.fn(), cancel: vi.fn() };
  const dialog = { open: vi.fn() };
  const notify = { success: vi.fn(), error: vi.fn() };

  const render = (rows: AttendanceDay[], mine: CorrectionRequest[] = []) => {
    api.today.mockReturnValue(of(today));
    api.timesheet.mockReturnValue(of({ month: '2026-11', rows, summary } satisfies Timesheet));
    corrections.mine.mockReturnValue(of(mine));
    const fixture = TestBed.createComponent(AttendanceComponent);
    fixture.detectChanges();
    return fixture;
  };
  const el = (f: { nativeElement: HTMLElement }) => f.nativeElement;
  const text = (f: { nativeElement: HTMLElement }) => (el(f).textContent ?? '').replace(/\s+/g, ' ');
  const linkButtons = (f: { nativeElement: HTMLElement }, label: string) =>
    [...el(f).querySelectorAll<HTMLButtonElement>('button.link')].filter(b => b.textContent?.trim() === label);

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(NOW));
    Object.values(corrections).forEach(m => m.mockReset());
    dialog.open.mockReset();
    notify.success.mockReset();
    notify.error.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: AttendanceService, useValue: api }, { provide: NotifyService, useValue: notify },
        { provide: CorrectionRequestsService, useValue: corrections }, { provide: MatDialog, useValue: dialog }
      ]
    });
  });
  afterEach(() => vi.useRealTimers());

  it('offers a request on a day with a record from the last 30 days', () => {
    const f = render([day('2026-11-02', 5)]);

    expect(linkButtons(f, 'Request correction').length).toBe(1);
  });

  it('offers nothing on a day with no record, a day still running, or a day older than 30 days', () => {
    const f = render([
      day('2026-11-02', null, 'Absent'),            // no record: nothing to correct
      day('2026-11-01', 6, 'InProgress'),           // still running
      day('2026-10-03', 7, 'MissedCheckout')        // 31 days ago
    ]);

    expect(linkButtons(f, 'Request correction').length).toBe(0);
  });

  it('offers the oldest allowed day, 30 days back', () => {
    const f = render([day('2026-10-04', 8)]);

    expect(linkButtons(f, 'Request correction').length).toBe(1);
  });

  it('shows "Correction requested" instead of the button for a day with a waiting request', () => {
    const f = render([day('2026-11-02', 5)], [request({ attendanceRecordId: 5 })]);

    expect(linkButtons(f, 'Request correction').length).toBe(0);
    expect(text(f)).toContain('Correction requested');
  });

  it('offers a new request again after the earlier one was decided', () => {
    const f = render([day('2026-11-02', 5)], [request({ attendanceRecordId: 5, status: 'Rejected', reviewComment: 'Door log says 5 PM', reviewedBy: 'Priya Shah' })]);

    expect(linkButtons(f, 'Request correction').length).toBe(1);
    expect(text(f)).not.toContain('Correction requested');
  });

  it('opens the request dialog for that day and reloads the requests after it saves', () => {
    dialog.open.mockReturnValue({ afterClosed: () => of('saved') });
    const target = day('2026-11-02', 5);
    const f = render([target]);
    corrections.mine.mockClear();

    linkButtons(f, 'Request correction')[0].click();

    expect(dialog.open).toHaveBeenCalledWith(RequestCorrectionDialogComponent, { data: { day: target } });
    expect(corrections.mine).toHaveBeenCalledTimes(1);
  });

  it('lists my requests with their status and the comment from HR, and only waiting ones can be cancelled', () => {
    const f = render([day('2026-11-02', 5)], [
      request({ id: 1 }),
      request({ id: 2, workDate: '2026-11-01', status: 'Rejected', reviewComment: 'Door log says 5 PM', reviewedBy: 'Priya Shah' })
    ]);

    expect(text(f)).toContain('My correction requests');
    expect(text(f)).toContain('"Door log says 5 PM"');
    expect(text(f)).toContain('Waiting');
    expect(linkButtons(f, 'Cancel request').length).toBe(1);
  });

  it('has no requests card when there are none', () => {
    const f = render([day('2026-11-02', 5)]);

    expect(text(f)).not.toContain('My correction requests');
  });

  it('cancels a waiting request and reloads the list', () => {
    corrections.cancel.mockReturnValue(of(request({ status: 'Cancelled' })));
    const f = render([day('2026-11-02', 5)], [request()]);
    corrections.mine.mockClear();

    linkButtons(f, 'Cancel request')[0].click();

    expect(corrections.cancel).toHaveBeenCalledWith(1);
    expect(notify.success).toHaveBeenCalledWith('Request cancelled');
    expect(corrections.mine).toHaveBeenCalledTimes(1);
  });

  it('shows the error and refreshes when a cancel fails, for example because HR just decided it', () => {
    corrections.cancel.mockReturnValue(throwError(() => new Error('conflict')));
    const f = render([day('2026-11-02', 5)], [request()]);
    corrections.mine.mockClear();

    linkButtons(f, 'Cancel request')[0].click();

    expect(notify.error).toHaveBeenCalled();
    expect(corrections.mine).toHaveBeenCalledTimes(1);
  });

  it('still shows the timesheet when the requests cannot be loaded', () => {
    api.today.mockReturnValue(of(today));
    api.timesheet.mockReturnValue(of({ month: '2026-11', rows: [day('2026-11-02', 5)], summary } satisfies Timesheet));
    corrections.mine.mockReturnValue(throwError(() => new Error('down')));
    const f = TestBed.createComponent(AttendanceComponent);
    f.detectChanges();

    expect(linkButtons(f, 'Request correction').length).toBe(1);
    expect(text(f)).not.toContain('My correction requests');
  });
});
