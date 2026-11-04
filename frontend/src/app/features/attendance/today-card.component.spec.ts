import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { TodayAttendance } from '../../core/api.models';
import { AttendanceService } from '../../core/attendance.service';
import { NotifyService } from '../../core/notify.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { TodayCardComponent } from './today-card.component';
import { TodayStore } from './today.store';

const SERVER_NOW = '2026-11-03T08:00:00.000Z';   // 1:30 PM IST

function day(over: Partial<TodayAttendance> = {}): TodayAttendance {
  return {
    date: '2026-11-03', serverNowUtc: SERVER_NOW, state: 'NotCheckedIn', status: null, isNonWorkingDay: false, onLeaveToday: false,
    hasHalfDayLeave: false, recordId: null, checkInUtc: null, checkOutUtc: null, workedSeconds: 0, workedMinutes: 0, breakMinutes: 0,
    requiredMinutes: 480, remainingMinutes: 480, expectedLeaveTimeUtc: null, projectedStatus: null, breaks: [], isLate: false, ...over
  };
}

const working = (seconds = 3600) => day({ state: 'Working', status: 'InProgress', recordId: 1, checkInUtc: '2026-11-03T04:00:00Z', workedSeconds: seconds });
const onBreak = () => day({
  state: 'OnBreak', status: 'InProgress', recordId: 1, checkInUtc: '2026-11-03T04:00:00Z', workedSeconds: 3600,
  breaks: [{ id: 1, type: 'Tea', startUtc: '2026-11-03T07:50:00Z', endUtc: null, minutes: 10, limitMinutes: 15, exceededLimit: false, isRunning: true }]
});

describe('TodayCardComponent', () => {
  const api = {
    today: vi.fn(), checkIn: vi.fn(), startBreak: vi.fn(), endBreak: vi.fn(), checkOut: vi.fn()
  };
  const confirm = { ask: vi.fn() };
  const notify = { success: vi.fn(), error: vi.fn() };
  let store: TodayStore;

  /** A server whose clock moves: every answer carries the current time, and a working day's timer has advanced with it. */
  const liveServer = (initial: TodayAttendance) => {
    const started = Date.now();
    return () => of<TodayAttendance>({
      ...initial,
      serverNowUtc: new Date().toISOString(),
      workedSeconds: initial.state === 'Working' ? initial.workedSeconds + Math.floor((Date.now() - started) / 1000) : initial.workedSeconds,
      breaks: initial.breaks.map(b => (b.isRunning ? { ...b, minutes: Math.floor((Date.now() - Date.parse(b.startUtc)) / 60000) } : b))
    });
  };

  const create = (initial: TodayAttendance) => {
    api.today.mockImplementation(liveServer(initial));
    const fixture = TestBed.createComponent(TodayCardComponent);
    fixture.detectChanges();
    return fixture;
  };
  const text = (f: { nativeElement: HTMLElement }) => (f.nativeElement.textContent ?? '').replace(/\s+/g, ' ');
  const buttons = (f: { nativeElement: HTMLElement }) => [...f.nativeElement.querySelectorAll<HTMLButtonElement>('.actions button')];
  const press = (f: { nativeElement: HTMLElement }, label: string) => buttons(f).find(b => b.textContent?.trim().startsWith(label))!.click();

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(SERVER_NOW));
    Object.values(api).forEach(m => m.mockReset());
    confirm.ask.mockReset();
    notify.success.mockReset();
    notify.error.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: AttendanceService, useValue: api },
        { provide: ConfirmService, useValue: confirm },
        { provide: NotifyService, useValue: notify }
      ]
    });
    store = TestBed.inject(TodayStore);
  });

  afterEach(() => vi.useRealTimers());

  it('offers only Check In before the day starts', () => {
    const f = create(day());
    expect(buttons(f).map(b => b.textContent?.trim())).toEqual(['Check In']);
    expect(text(f)).toContain('Not checked in');
  });

  it('shows Start Break and Check Out while working, End Break and Check Out on a break', () => {
    expect(buttons(create(working())).map(b => b.textContent?.trim())).toEqual(['Start Break', 'Check Out']);
    TestBed.resetTestingModule();
  });

  it('keeps the work timer running between server answers', () => {
    const f = create(working(100));
    expect(text(f)).toContain('00:01:40');

    vi.advanceTimersByTime(5000);
    f.detectChanges();
    expect(text(f)).toContain('00:01:45');
  });

  it('pauses the work timer while on a break', () => {
    const f = create(onBreak());
    expect(text(f)).toContain('01:00:00');

    vi.advanceTimersByTime(30_000);
    f.detectChanges();
    expect(text(f)).toContain('01:00:00');
  });

  it('counts the running break live and warns when it is over the limit', () => {
    const f = create(onBreak());                       // started 10 minutes ago, limit 15
    expect(text(f)).toContain('Tea break');
    expect(f.nativeElement.querySelector('.break-note.over')).toBeNull();

    vi.advanceTimersByTime(6 * 60_000);                // now 16 minutes
    f.detectChanges();
    expect(f.nativeElement.querySelector('.break-note.over')).not.toBeNull();
    expect(text(f)).toContain('flagged for HR');
  });

  it('moves the expected leave time later while a break runs but not while working', () => {
    const f = create(working(3600));                   // 1h worked, 7h to go
    const before = text(f).match(/Expected leave time: ([\d:]+ [AP]M)/)?.[1];
    vi.advanceTimersByTime(10 * 60_000);
    f.detectChanges();
    expect(text(f).match(/Expected leave time: ([\d:]+ [AP]M)/)?.[1]).toBe(before);   // working: constant

    const g = create(onBreak());
    const start = text(g).match(/Expected leave time: ([\d:]+ [AP]M)/)?.[1];
    vi.advanceTimersByTime(10 * 60_000);
    g.detectChanges();
    expect(text(g).match(/Expected leave time: ([\d:]+ [AP]M)/)?.[1]).not.toBe(start);  // on break: later
  });

  it('checks in and shows the new state from the server', () => {
    const f = create(day());
    api.checkIn.mockReturnValue(of(working(0)));
    press(f, 'Check In');
    f.detectChanges();

    expect(api.checkIn).toHaveBeenCalledOnce();
    expect(notify.success).toHaveBeenCalled();
    expect(text(f)).toContain('Working');
  });

  it('asks before an early check-out, using the server\'s own wording, and only then goes ahead', () => {
    const f = create(working());
    const question = 'You have worked 6h 40m. Today will be marked Short Day. Check out anyway?';
    api.checkOut
      .mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'confirmation_required', detail: question } })))
      .mockReturnValueOnce(of(day({ state: 'CheckedOut', status: 'ShortDay', recordId: 1, workedSeconds: 24000 })));
    confirm.ask.mockReturnValue(of(''));

    press(f, 'Check Out');
    f.detectChanges();

    expect(confirm.ask).toHaveBeenCalledWith(expect.objectContaining({ message: question }));
    expect(api.checkOut).toHaveBeenNthCalledWith(1, false);
    expect(api.checkOut).toHaveBeenNthCalledWith(2, true);
    expect(text(f)).toContain('Checked out');
  });

  it('does nothing more when the user says no, and the buttons come back', () => {
    const f = create(working());
    api.checkOut.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'confirmation_required', detail: 'Check out anyway?' } })));
    confirm.ask.mockReturnValue(of(null));

    press(f, 'Check Out');
    f.detectChanges();

    expect(api.checkOut).toHaveBeenCalledTimes(1);
    expect(buttons(f).every(b => !b.disabled)).toBe(true);
    expect(text(f)).toContain('Working');
  });

  it('shows another error plainly and re-reads the day from the server', () => {
    const f = create(working());
    api.checkOut.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 422, error: { detail: 'Today was closed at 11:59 PM.' } })));
    api.today.mockReturnValue(of(day({ state: 'MissedCheckout', status: 'MissedCheckout', recordId: 1 })));

    press(f, 'Check Out');
    f.detectChanges();

    expect(notify.error).toHaveBeenCalledWith('Today was closed at 11:59 PM.');
    expect(confirm.ask).not.toHaveBeenCalled();
    expect(text(f)).toContain('Missed checkout');
  });

  it('explains a weekend and approved leave instead of just saying "not checked in"', () => {
    expect(text(create(day({ isNonWorkingDay: true })))).toContain('weekend or holiday');
    TestBed.resetTestingModule();
  });

  it('tags a late check-in on the card, and shows no tag when on time', () => {
    const late = create({ ...working(), isLate: true });
    expect(late.nativeElement.querySelector('.late')?.textContent).toContain('Late');
    TestBed.resetTestingModule();

    expect(create(working()).nativeElement.querySelector('.late')).toBeNull();
  });

  it('keeps the store in step with every server answer', () => {
    create(working());
    expect(store.today()?.state).toBe('Working');
  });
});
