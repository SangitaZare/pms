import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CorrectionRequest } from '../../core/api.models';
import { AuthService } from '../../core/auth.service';
import { CorrectionRequestsService } from '../../core/correction-requests.service';
import { NotifyService } from '../../core/notify.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { HrCorrectionsComponent } from './hr-corrections.page';

const request = (over: Partial<CorrectionRequest> = {}): CorrectionRequest => ({
  id: 1, employeeId: 14, employeeCode: 'EMP0014', employeeName: 'Rahul Patil', attendanceRecordId: 5, workDate: '2026-11-02',
  originalCheckInUtc: '2026-11-02T04:00:00Z', originalCheckOutUtc: null, requestedCheckInUtc: '2026-11-02T04:00:00Z', requestedCheckOutUtc: '2026-11-02T13:00:00Z',
  reason: 'Forgot to check out', status: 'Pending', recordStatus: 'MissedCheckout', reviewedBy: null, reviewedAtUtc: null, reviewComment: null,
  createdAtUtc: '2026-11-03T05:00:00Z', ...over
});
const page = (items: CorrectionRequest[], total = items.length) => ({ items, total, page: 1, pageSize: 15 });

describe('HrCorrectionsComponent', () => {
  const api = { list: vi.fn(), approve: vi.fn(), reject: vi.fn() };
  const confirm = { ask: vi.fn() };
  const notify = { success: vi.fn(), error: vi.fn() };
  let meId: number;

  const render = () => {
    const fixture = TestBed.createComponent(HrCorrectionsComponent);
    fixture.detectChanges();
    return fixture;
  };
  const el = (f: { nativeElement: HTMLElement }) => f.nativeElement;
  const text = (f: { nativeElement: HTMLElement }) => (el(f).textContent ?? '').replace(/\s+/g, ' ');
  const button = (f: { nativeElement: HTMLElement }, label: string) =>
    [...el(f).querySelectorAll<HTMLButtonElement>('button')].find(b => b.textContent?.trim().startsWith(label))!;

  beforeEach(() => {
    meId = 2;   // Priya, HR
    Object.values(api).forEach(m => m.mockReset());
    confirm.ask.mockReset();
    notify.success.mockReset();
    notify.error.mockReset();
    api.list.mockReturnValue(of(page([request()])));
    TestBed.configureTestingModule({
      providers: [
        { provide: CorrectionRequestsService, useValue: api },
        { provide: ConfirmService, useValue: confirm },
        { provide: NotifyService, useValue: notify },
        { provide: AuthService, useValue: { user: () => ({ employeeId: meId }) } }
      ]
    });
  });

  it('opens on the waiting requests, oldest first from the server, and shows how many wait', () => {
    api.list.mockImplementation((q: { pageSize: number }) => of(q.pageSize === 1 ? page([], 4) : page([request()], 4)));
    const f = render();

    expect(api.list).toHaveBeenCalledWith({ status: 'Pending', page: 1, pageSize: 15 });
    expect(text(f)).toContain('Pending (4)');
  });

  it('shows what is recorded next to what the employee asked for, and why', () => {
    const f = render();

    expect(text(f)).toContain('Rahul Patil');
    expect(text(f)).toContain('Recorded 9:30 AM to no check-out');
    expect(text(f)).toContain('Asked for 9:30 AM to 6:30 PM');
    expect(text(f)).toContain('"Forgot to check out"');
  });

  it('says so when nothing is waiting', () => {
    api.list.mockReturnValue(of(page([])));
    const f = render();

    expect(text(f)).toContain('No correction requests are waiting.');
  });

  it('approves only after HR confirms, with the optional comment, then reloads', () => {
    confirm.ask.mockReturnValue(of('Checked the door log'));
    api.approve.mockReturnValue(of(request({ status: 'Approved' })));
    const f = render();
    api.list.mockClear();

    button(f, 'Approve').click();

    const options = confirm.ask.mock.calls[0][0];
    expect(options.title).toBe('Approve this correction?');
    expect(options.message).toContain('9:30 AM to 6:30 PM');
    expect(options.message).toContain('breaks stay as recorded');
    expect(options.inputRequired).toBeUndefined();   // the comment is optional when approving
    expect(api.approve).toHaveBeenCalledWith(1, 'Checked the door log');
    expect(notify.success).toHaveBeenCalledWith("Rahul Patil's attendance corrected");
    expect(api.list).toHaveBeenCalled();
  });

  it('does nothing when HR cancels the approval', () => {
    confirm.ask.mockReturnValue(of(null));
    const f = render();

    button(f, 'Approve').click();

    expect(api.approve).not.toHaveBeenCalled();
  });

  it('rejects with the required comment HR types', () => {
    confirm.ask.mockReturnValue(of('The door log shows you left at 5 PM'));
    api.reject.mockReturnValue(of(request({ status: 'Rejected' })));
    const f = render();

    button(f, 'Reject').click();

    const options = confirm.ask.mock.calls[0][0];
    expect(options.inputRequired).toBe(true);
    expect(options.tone).toBe('danger');
    expect(api.reject).toHaveBeenCalledWith(1, 'The door log shows you left at 5 PM');
    expect(notify.success).toHaveBeenCalledWith("Rahul Patil's request rejected");
  });

  it('shows the reason and refreshes when the server refuses, for example because the breaks no longer fit', () => {
    confirm.ask.mockReturnValue(of(''));
    api.approve.mockReturnValue(throwError(() => ({ status: 422, error: { detail: 'The requested times do not fit around the recorded breaks.' } })));
    const f = render();
    api.list.mockClear();

    button(f, 'Approve').click();

    expect(notify.error).toHaveBeenCalled();
    expect(api.list).toHaveBeenCalled();
  });

  it('gives HR no buttons on their own request and says who decides it', () => {
    meId = 14;   // the request is Rahul's; pretend the signed-in HR is the one who asked
    const f = render();

    expect(button(f, 'Approve')).toBeUndefined();
    expect(button(f, 'Reject')).toBeUndefined();
    expect(text(f)).toContain('Your own request: another HR or an Admin decides.');
  });

  it('lists every status on the All tab with the decision and comment shown', () => {
    const decided = request({ id: 2, status: 'Rejected', reviewedBy: 'Priya Shah', reviewComment: 'Door log says 5 PM' });
    api.list.mockImplementation((q: { status?: string; pageSize: number }) => of(q.pageSize === 1 ? page([], 0) : page([decided])));
    const f = render();
    api.list.mockClear();

    button(f, 'All requests').click();
    f.detectChanges();

    expect(api.list).toHaveBeenCalledWith({ status: null, page: 1, pageSize: 15 });
    expect(text(f)).toContain('Rejected');
    expect(text(f)).toContain('Rejected by Priya Shah: "Door log says 5 PM"');
    expect(button(f, 'Approve')).toBeUndefined();
  });

  it('filters the All tab by status', () => {
    const f = render();
    button(f, 'All requests').click();
    f.detectChanges();
    api.list.mockClear();

    const select = el(f).querySelector<HTMLSelectElement>('select')!;
    select.value = select.options[2].value;     // Approved
    select.dispatchEvent(new Event('change'));
    f.detectChanges();

    expect(api.list).toHaveBeenCalledWith(expect.objectContaining({ status: 'Approved' }));
  });

  it('loads the next page when there are more', () => {
    api.list.mockImplementation((q: { page: number; pageSize: number }) =>
      of(q.pageSize === 1 ? page([], 20) : page([request({ id: q.page })], 20)));
    const f = render();
    expect(text(f)).toContain('Load more');
    api.list.mockClear();

    button(f, 'Load more').click();
    f.detectChanges();

    expect(api.list).toHaveBeenCalledWith({ status: 'Pending', page: 2, pageSize: 15 });
  });

  it('shows the error and stops the spinner when loading fails', () => {
    api.list.mockReturnValue(throwError(() => ({ status: 500, error: { detail: 'down' } })));
    const f = render();

    expect(notify.error).toHaveBeenCalled();
    expect(text(f)).toContain('No correction requests are waiting.');
  });
});
