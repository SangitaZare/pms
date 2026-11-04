import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AttendanceDay, Timesheet, TodayAttendance } from '../../core/api.models';
import { AttendanceService } from '../../core/attendance.service';
import { CorrectionRequestsService } from '../../core/correction-requests.service';
import { NotifyService } from '../../core/notify.service';
import { AttendanceComponent } from './attendance.page';

const NOW = '2026-11-03T08:00:00.000Z';   // Tue 3 Nov 2026, 1:30 PM IST

const summary = { fullDays: 0, shortDays: 0, halfDays: 0, absentDays: 0, leaveDays: 0, extraDays: 0, missedCheckouts: 0, totalWorkedMinutes: 0, lateDays: 0 };
const row = (date: string, status: AttendanceDay['status'] = 'Absent'): AttendanceDay => ({
  date, recordId: null, checkInUtc: null, checkOutUtc: null, breakMinutes: null, workedMinutes: null, status, isCorrected: false, breakLimitExceeded: false, isLate: false
});
const today: TodayAttendance = {
  date: '2026-11-03', serverNowUtc: NOW, state: 'NotCheckedIn', status: null, isNonWorkingDay: false, onLeaveToday: false, hasHalfDayLeave: false,
  recordId: null, checkInUtc: null, checkOutUtc: null, workedSeconds: 0, workedMinutes: 0, breakMinutes: 0, requiredMinutes: 480, remainingMinutes: 480,
  expectedLeaveTimeUtc: null, projectedStatus: null, breaks: [], isLate: false
};

describe('AttendanceComponent timesheet', () => {
  const api = { today: vi.fn(), timesheet: vi.fn(), checkIn: vi.fn(), startBreak: vi.fn(), endBreak: vi.fn(), checkOut: vi.fn() };

  const render = (rows: AttendanceDay[]) => {
    api.today.mockReturnValue(of(today));
    api.timesheet.mockReturnValue(of({ month: '2026-11', rows, summary } satisfies Timesheet));
    const fixture = TestBed.createComponent(AttendanceComponent);
    fixture.detectChanges();
    return fixture;
  };
  const dates = (f: { nativeElement: HTMLElement }) =>
    [...f.nativeElement.querySelectorAll('tbody tr')].map(tr => (tr.querySelector('td')?.textContent ?? '').trim());

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(NOW));
    TestBed.configureTestingModule({
      providers: [
        { provide: AttendanceService, useValue: api }, { provide: NotifyService, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: CorrectionRequestsService, useValue: { mine: () => of([]) } }, { provide: MatDialog, useValue: { open: vi.fn() } }
      ]
    });
  });
  afterEach(() => vi.useRealTimers());

  it('starts the current month with an open row for today when there is no record yet', () => {
    const f = render([row('2026-11-02')]);
    expect(dates(f)).toEqual(['Tue, 3 Nov', 'Mon, 2 Nov']);
    expect(f.nativeElement.querySelector('tbody tr')!.textContent).toContain('Today');
  });

  it('shows the open row even on a first day with no other rows', () => {
    const f = render([]);
    expect(dates(f)).toEqual(['Tue, 3 Nov']);
    expect(f.nativeElement.textContent).not.toContain('No attendance for');
  });

  it('does not duplicate today when the API already returned it', () => {
    const f = render([row('2026-11-03', 'Working' as AttendanceDay['status']), row('2026-11-02')]);
    expect(dates(f)).toEqual(['Tue, 3 Nov', 'Mon, 2 Nov']);
    expect(f.nativeElement.querySelector('tbody')!.textContent).not.toContain('Today');
  });
});
