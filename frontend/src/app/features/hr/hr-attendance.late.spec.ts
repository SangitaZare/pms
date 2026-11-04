import { TestBed } from '@angular/core/testing';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatDialog } from '@angular/material/dialog';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AttendanceReportRow, LateSummary } from '../../core/api.models';
import { AttendanceService } from '../../core/attendance.service';
import { EmployeesService } from '../../core/employees.service';
import { NotifyService } from '../../core/notify.service';
import { HrAttendanceComponent } from './hr-attendance.page';

const row = (over: Partial<AttendanceReportRow> = {}): AttendanceReportRow => ({
  recordId: 1, employeeId: 14, employeeCode: 'EMP0014', employeeName: 'Rahul Patil', date: '2026-11-03',
  checkInUtc: '2026-11-03T04:45:00Z', checkOutUtc: '2026-11-03T13:00:00Z', breakMinutes: 60, workedMinutes: 450,
  status: 'ShortDay', isCorrected: false, breakLimitExceeded: false, isLate: true, ...over
});
const summary = (over: Partial<LateSummary> = {}): LateSummary => ({
  month: '2026-11', lateAfterMinutes: 585,
  rows: [
    { employeeId: 14, employeeCode: 'EMP0014', employeeName: 'Rahul Patil', department: 'Engineering', daysWorked: 4, lateDays: 3 },
    { employeeId: 21, employeeCode: 'EMP0021', employeeName: 'Sneha Kulkarni', department: 'Design', daysWorked: 3, lateDays: 0 }
  ], ...over
});

describe('HrAttendanceComponent late arrivals', () => {
  const api = { report: vi.fn(), live: vi.fn(), lateSummary: vi.fn(), exportReport: vi.fn() };
  const employeesApi = { list: vi.fn(), departments: vi.fn() };
  const notify = { success: vi.fn(), error: vi.fn() };

  const render = () => {
    const fixture = TestBed.createComponent(HrAttendanceComponent);
    fixture.detectChanges();
    return fixture;
  };
  const el = (f: { nativeElement: HTMLElement }) => f.nativeElement;
  const text = (f: { nativeElement: HTMLElement }) => (el(f).textContent ?? '').replace(/\s+/g, ' ');
  const tab = (f: { nativeElement: HTMLElement }, label: string) =>
    [...el(f).querySelectorAll<HTMLButtonElement>('.tab')].find(b => b.textContent?.trim() === label)!;
  const wait = () => new Promise(resolve => setTimeout(resolve, 250));   // the report filters are debounced

  afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); });

  beforeEach(() => {
    // The test DOM has no matchMedia, which the date field uses to pick its phone-style picker.
    vi.stubGlobal('matchMedia', () => ({
      matches: false, media: '', addListener: () => undefined, removeListener: () => undefined,
      addEventListener: () => undefined, removeEventListener: () => undefined
    }));
    Object.values(api).forEach(m => m.mockReset());
    Object.values(employeesApi).forEach(m => m.mockReset());
    notify.error.mockReset();
    api.report.mockReturnValue(of({ items: [row()], total: 1, page: 1, pageSize: 50 }));
    api.lateSummary.mockReturnValue(of(summary()));
    api.live.mockReturnValue(of({ asOfUtc: '2026-11-04T08:00:00Z', summary: {}, rows: [] }));   // the page loads the live view when it starts
    employeesApi.list.mockReturnValue(of({ items: [], total: 0, page: 1, pageSize: 100 }));
    employeesApi.departments.mockReturnValue(of([]));
    TestBed.configureTestingModule({
      providers: [
        provideNativeDateAdapter(),
        { provide: AttendanceService, useValue: api }, { provide: EmployeesService, useValue: employeesApi },
        { provide: MatDialog, useValue: { open: vi.fn() } }, { provide: NotifyService, useValue: notify }
      ]
    });
  });

  it('marks a late check-in in the report', async () => {
    const f = render();
    await wait();
    f.detectChanges();

    expect(el(f).querySelector('tbody .late')?.textContent).toContain('Late');
  });

  it('shows no mark for an on-time day', async () => {
    api.report.mockReturnValue(of({ items: [row({ isLate: false })], total: 1, page: 1, pageSize: 50 }));
    const f = render();
    await wait();
    f.detectChanges();

    expect(el(f).querySelector('tbody .late')).toBeNull();
  });

  it('asks only for late days when "Late only" is ticked, and exports the same filter', async () => {
    api.exportReport.mockReturnValue(of(new Blob(['x'])));
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:x');
    vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
    const f = render();
    await wait();
    api.report.mockClear();

    const box = el(f).querySelector<HTMLInputElement>('.check input')!;
    box.checked = true;
    box.dispatchEvent(new Event('change'));
    await wait();
    f.detectChanges();

    expect(api.report).toHaveBeenCalledWith(expect.objectContaining({ lateOnly: true }));

    el(f).querySelector<HTMLButtonElement>('button.export')!.click();
    expect(api.exportReport).toHaveBeenCalledWith(expect.objectContaining({ lateOnly: true }));
  });

  it('opens the late arrivals tab for this month with each person\'s days, late days and rate', () => {
    const f = render();

    tab(f, 'Late arrivals').click();
    f.detectChanges();

    expect(api.lateSummary).toHaveBeenCalledWith(new Date().toISOString().slice(0, 7) === '2026-11' ? '2026-11' : expect.stringMatching(/^\d{4}-\d{2}$/));
    expect(text(f)).toContain('Late means checking in after 9:45 AM (IST).');
    const cells = [...el(f).querySelectorAll('tbody tr')].map(tr => [...tr.querySelectorAll('td')].map(td => td.textContent!.trim()));
    expect(cells[0].slice(1)).toEqual(['Engineering', '4', '3', '75%']);
    expect(cells[0][0]).toContain('Rahul Patil');
    expect(cells[1].slice(1)).toEqual(['Design', '3', '0', '0%']);
    expect(cells[1][0]).toContain('Sneha Kulkarni');
  });

  it('says so when late marks are switched off', () => {
    api.lateSummary.mockReturnValue(of(summary({ lateAfterMinutes: 1440 })));
    const f = render();

    tab(f, 'Late arrivals').click();
    f.detectChanges();

    expect(text(f)).toContain('Late marks are switched off in Settings.');
  });

  it('says so when nobody has attendance in the month', () => {
    api.lateSummary.mockReturnValue(of(summary({ rows: [] })));
    const f = render();

    tab(f, 'Late arrivals').click();
    f.detectChanges();

    expect(text(f)).toContain('No attendance in');
  });

  it('moves between months, and cannot go past the current one', () => {
    const f = render();
    tab(f, 'Late arrivals').click();
    f.detectChanges();
    const next = el(f).querySelector<HTMLButtonElement>('button[aria-label="Next month"]')!;
    expect(next.disabled).toBe(true);

    api.lateSummary.mockClear();
    el(f).querySelector<HTMLButtonElement>('button[aria-label="Previous month"]')!.click();
    f.detectChanges();

    expect(api.lateSummary).toHaveBeenCalledTimes(1);
    expect(el(f).querySelector<HTMLButtonElement>('button[aria-label="Next month"]')!.disabled).toBe(false);
  });

  it('shows the error with a retry when the summary cannot be loaded', () => {
    api.lateSummary.mockReturnValue(throwError(() => ({ status: 500, error: { detail: 'down' } })));
    const f = render();

    tab(f, 'Late arrivals').click();
    f.detectChanges();

    expect(notify.error).toHaveBeenCalled();
    expect(text(f)).toContain('Could not load the summary.');

    api.lateSummary.mockReturnValue(of(summary()));
    el(f).querySelector<HTMLButtonElement>('.empty button')!.click();
    f.detectChanges();
    expect(text(f)).toContain('Rahul Patil');
  });
});
