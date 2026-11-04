import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AttendanceDay } from '../../core/api.models';
import { CorrectionRequestsService } from '../../core/correction-requests.service';
import { NotifyService } from '../../core/notify.service';
import { RequestCorrectionDialogComponent } from './request-correction-dialog.component';

const missedCheckout: AttendanceDay = {
  date: '2026-11-02', recordId: 5, checkInUtc: '2026-11-02T04:00:00Z', checkOutUtc: null, breakMinutes: 0, workedMinutes: null,
  status: 'MissedCheckout', isCorrected: false, breakLimitExceeded: false, isLate: false
};

describe('RequestCorrectionDialogComponent', () => {
  const api = { create: vi.fn() };
  const ref = { close: vi.fn() };
  const notify = { success: vi.fn(), error: vi.fn() };

  const open = (day: AttendanceDay = missedCheckout) => {
    TestBed.configureTestingModule({
      providers: [
        { provide: CorrectionRequestsService, useValue: api },
        { provide: MatDialogRef, useValue: ref },
        { provide: NotifyService, useValue: notify },
        { provide: MAT_DIALOG_DATA, useValue: { day } }
      ]
    });
    const fixture = TestBed.createComponent(RequestCorrectionDialogComponent);
    fixture.detectChanges();
    return fixture;
  };
  const el = (f: { nativeElement: HTMLElement }) => f.nativeElement;
  const text = (f: { nativeElement: HTMLElement }) => (el(f).textContent ?? '').replace(/\s+/g, ' ');
  const type = (f: ReturnType<typeof open>, selector: string, value: string) => {
    const input = el(f).querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    f.detectChanges();
  };
  const submit = (f: ReturnType<typeof open>) => { el(f).querySelector('form')!.dispatchEvent(new Event('submit')); f.detectChanges(); };
  const send = (f: ReturnType<typeof open>) => el(f).querySelector<HTMLButtonElement>('button[type=submit]')!;
  const value = (f: ReturnType<typeof open>, selector: string) => el(f).querySelector<HTMLInputElement>(selector)!.value;

  beforeEach(() => {
    api.create.mockReset();
    ref.close.mockReset();
    notify.success.mockReset();
    api.create.mockReturnValue(of({}));
  });

  it('starts from what is recorded, in IST, with the check-out empty when there is none', () => {
    const f = open();

    expect(text(f)).toContain('2 Nov');
    expect(text(f)).toContain('recorded 9:30 AM to no check-out');
    expect(text(f)).toContain('Missed Checkout');
    expect(value(f, '#rc-in')).toBe('09:30');
    expect(value(f, '#rc-out')).toBe('');
  });

  it('starts from both times when the day has a check-out', () => {
    const f = open({ ...missedCheckout, checkOutUtc: '2026-11-02T12:00:00Z', status: 'ShortDay' });

    expect(value(f, '#rc-out')).toBe('17:30');
    expect(text(f)).toContain('recorded 9:30 AM to 5:30 PM');
  });

  it('cannot be sent until a check-out and a reason of 10 characters are given', () => {
    const f = open();
    expect(send(f).disabled).toBe(true);

    type(f, '#rc-out', '18:30');
    expect(send(f).disabled).toBe(true);

    type(f, '#rc-why', 'too short');
    expect(send(f).disabled).toBe(true);

    type(f, '#rc-why', 'I forgot to check out');
    expect(send(f).disabled).toBe(false);
  });

  it('sends the day, the two times as IST instants and the trimmed reason, then closes', () => {
    const f = open();
    type(f, '#rc-out', '18:30');
    type(f, '#rc-why', '   I forgot to check out   ');

    submit(f);

    expect(api.create).toHaveBeenCalledWith({
      attendanceRecordId: 5, checkIn: '2026-11-02T09:30:00+05:30', checkOut: '2026-11-02T18:30:00+05:30', reason: 'I forgot to check out'
    });
    expect(notify.success).toHaveBeenCalledWith('Request sent. HR has been notified.');
    expect(ref.close).toHaveBeenCalledWith('saved');
  });

  it('lets the employee correct the check-in as well', () => {
    const f = open();
    type(f, '#rc-in', '09:00');
    type(f, '#rc-out', '18:00');
    type(f, '#rc-why', 'Arrived early for a release');

    submit(f);

    expect(api.create).toHaveBeenCalledWith(expect.objectContaining({ checkIn: '2026-11-02T09:00:00+05:30', checkOut: '2026-11-02T18:00:00+05:30' }));
  });

  it('refuses a check-out that is not after the check-in, without calling the server', () => {
    const f = open();
    type(f, '#rc-out', '09:30');
    type(f, '#rc-why', 'I forgot to check out');

    submit(f);

    expect(api.create).not.toHaveBeenCalled();
    expect(text(f)).toContain('Check-out must be after check-in.');
  });

  it('refuses a reason that is only spaces', () => {
    const f = open();
    type(f, '#rc-out', '18:30');
    type(f, '#rc-why', '            ');

    submit(f);

    expect(api.create).not.toHaveBeenCalled();
  });

  it('counts down the characters left in the reason', () => {
    const f = open();
    type(f, '#rc-why', 'x'.repeat(390));

    expect(text(f)).toContain('10 characters left');

    type(f, '#rc-why', 'x'.repeat(401));
    expect(text(f)).toContain('-1 characters left');
    expect(send(f).disabled).toBe(true);
  });

  it('shows what the server rejects next to the field and stays open', () => {
    api.create.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 400, error: { title: 'Validation failed', detail: 'x', errors: { checkOut: ['Your recorded breaks must fall between check-in and check-out.'] } }
    })));
    const f = open();
    type(f, '#rc-out', '10:00');
    type(f, '#rc-why', 'I forgot to check out');

    submit(f);

    expect(ref.close).not.toHaveBeenCalled();
    expect(text(f)).toContain('Your recorded breaks must fall between check-in and check-out.');
  });

  it('shows a rule the server enforces, such as one request per day, as a general error', () => {
    api.create.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 422, error: { title: 'Rule', detail: 'You already have a request waiting for this day.', code: 'request_pending' }
    })));
    const f = open();
    type(f, '#rc-out', '18:30');
    type(f, '#rc-why', 'I forgot to check out');

    submit(f);

    expect(el(f).querySelector('[role=alert]')?.textContent).toContain('You already have a request waiting for this day.');
    expect(ref.close).not.toHaveBeenCalled();
  });

  it('closes without sending when cancelled', () => {
    const f = open();

    [...el(f).querySelectorAll<HTMLButtonElement>('button')].find(b => b.textContent?.trim() === 'Cancel')!.click();

    expect(ref.close).toHaveBeenCalledWith();
    expect(api.create).not.toHaveBeenCalled();
  });
});
