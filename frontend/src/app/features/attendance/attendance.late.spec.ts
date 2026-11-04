import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AttendanceDay, Timesheet, TodayAttendance } from '../../core/api.models';
import { AttendanceService } from '../../core/attendance.service';
import { CorrectionRequestsService } from '../../core/correction-requests.service';
import { NotifyService } from '../../core/notify.service';
import { AttendanceComponent } from './attendance.page';

const NOW = '2026-11-04T08:00:00.000Z';   // Wed 4 Nov 2026, 1:30 PM IST

const today: TodayAttendance = {
  date: '2026-11-04', serverNowUtc: NOW, state: 'NotCheckedIn', status: null, isNonWorkingDay: false, onLeaveToday: false, hasHalfDayLeave: false,
  recordId: null, checkInUtc: null, checkOutUtc: null, workedSeconds: 0, workedMinutes: 0, breakMinutes: 0, requiredMinutes: 480, remainingMinutes: 480,
  expectedLeaveTimeUtc: null, projectedStatus: null, breaks: [], isLate: false
};
const day = (date: string, isLate: boolean): AttendanceDay => ({
  date, recordId: 5, checkInUtc: `${date}T04:30:00Z`, checkOutUtc: `${date}T13:00:00Z`, breakMinutes: 60, workedMinutes: 450,
  status: 'ShortDay', isCorrected: false, breakLimitExceeded: false, isLate
});
const summary = (lateDays: number) => ({ fullDays: 0, shortDays: 2, halfDays: 0, absentDays: 0, leaveDays: 0, extraDays: 0, missedCheckouts: 0, totalWorkedMinutes: 900, lateDays });

describe('AttendanceComponent late marks', () => {
  const api = { today: vi.fn(), timesheet: vi.fn() };

  const render = (rows: AttendanceDay[], lateDays: number) => {
    api.today.mockReturnValue(of(today));
    api.timesheet.mockReturnValue(of({ month: '2026-11', rows, summary: summary(lateDays) } satisfies Timesheet));
    const fixture = TestBed.createComponent(AttendanceComponent);
    fixture.detectChanges();
    return fixture;
  };
  const text = (f: { nativeElement: HTMLElement }) => (f.nativeElement.textContent ?? '').replace(/\s+/g, ' ');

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

  it('tags a late day and counts late days in the month summary', () => {
    const f = render([day('2026-11-03', true), day('2026-11-02', false)], 1);

    expect(f.nativeElement.querySelectorAll('tbody .late').length).toBe(1);
    expect(text(f)).toContain('1 Late');
  });

  it('shows nothing about late when the month has none', () => {
    const f = render([day('2026-11-03', false), day('2026-11-02', false)], 0);

    expect(f.nativeElement.querySelector('tbody .late')).toBeNull();
    expect(text(f)).not.toContain(' Late');
  });
});
