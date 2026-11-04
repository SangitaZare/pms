import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { combineLatest, debounceTime, distinctUntilChanged, startWith } from 'rxjs';
import { AttendanceReportRow, AttendanceStatus, Department, Employee, LiveAttendance } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { AttendanceService } from '../../core/attendance.service';
import { EmployeesService } from '../../core/employees.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { AvatarComponent } from '../../shared/avatar.component';
import { saveBlob } from '../../shared/download';
import { DateFieldComponent } from '../../shared/date-field.component';
import { formatDuration, fromIsoDate, toIsoDate, todayIst } from '../../shared/dates';
import { IconComponent } from '../../shared/icon.component';
import { PIPES } from '../../shared/pipes';
import { StatusBadgeComponent } from '../../shared/status-badge.component';
import { CorrectionDialogComponent } from './correction-dialog.component';

const PAGE_SIZE = 50;
const STATUSES: { value: AttendanceStatus; label: string }[] = [
  { value: 'FullDay', label: 'Full Day' }, { value: 'ShortDay', label: 'Short Day' }, { value: 'HalfDay', label: 'Half Day' },
  { value: 'Absent', label: 'Absent' }, { value: 'OnLeave', label: 'On Leave' }, { value: 'MissedCheckout', label: 'Missed Checkout' },
  { value: 'ExtraDay', label: 'Extra Day' }, { value: 'InProgress', label: 'In progress' }
];

@Component({
  selector: 'app-hr-attendance',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, AvatarComponent, DateFieldComponent, IconComponent, StatusBadgeComponent, PIPES],
  template: `
    <div class="page">
      <div class="tabs">
        <button type="button" class="tab" [class.tab-active]="tab() === 'report'" (click)="tab.set('report')">Date-range report</button>
        <button type="button" class="tab" [class.tab-active]="tab() === 'live'" (click)="openLive()">Live today</button>
      </div>

      @if (tab() === 'report') {
        <div class="filters">
          <div class="d"><app-date-field label="From" [control]="from" placeholder="From" [showErrors]="false" /></div>
          <div class="d"><app-date-field label="To" [control]="to" placeholder="To" [showErrors]="false" [min]="from.value" /></div>
          <select class="input sel" [formControl]="employee" aria-label="Employee">
            <option [ngValue]="null">All employees</option>
            @for (e of employees(); track e.id) { <option [ngValue]="e.id">{{ e.fullName }}</option> }
          </select>
          <select class="input sel" [formControl]="status" aria-label="Status">
            <option [ngValue]="null">All statuses</option>
            @for (s of statuses; track s.value) { <option [ngValue]="s.value">{{ s.label }}</option> }
          </select>
          <button type="button" class="btn btn-outline btn-sm export" [disabled]="exporting() || !!rangeError() || !from.value || !to.value" (click)="export()">
            <app-icon name="download" [size]="15" /> {{ exporting() ? 'Exporting…' : 'Export CSV' }}
          </button>
        </div>
        @if (rangeError(); as e) { <div class="form-error">{{ e }}</div> }

        <div class="card" style="overflow: hidden">
          @if (report(); as r) {
            <div class="table-scroll">
              <table class="tbl">
                <thead><tr><th>Employee</th><th>Date</th><th>Check in</th><th>Check out</th><th>Break</th><th>Worked</th><th>Status</th><th></th></tr></thead>
                <tbody>
                  @for (row of r.items; track $index) {
                    <tr>
                      <td><div class="who"><app-avatar [name]="row.employeeName" [size]="26" />{{ row.employeeName }}</div></td>
                      <td>{{ row.date | dayMonth }}</td>
                      <td>{{ row.checkInUtc | istTime }}</td>
                      <td>{{ row.checkOutUtc | istTime }}</td>
                      <td>{{ row.breakMinutes === null ? '—' : duration(row.breakMinutes) }}@if (row.breakLimitExceeded) { <span class="flag" title="A break went over its limit">!</span> }</td>
                      <td>{{ row.workedMinutes === null ? '—' : duration(row.workedMinutes) }}</td>
                      <td><app-status-badge [status]="row.status" />@if (row.isCorrected) { <span class="corrected">corrected</span> }</td>
                      <td style="text-align: right">@if (row.recordId && row.status !== 'InProgress') { <button type="button" class="link" (click)="correct(row)">Correct</button> }</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="8"><div class="empty">No attendance in this range</div></td></tr>
                  }
                </tbody>
              </table>
            </div>
          } @else if (loadingReport()) {
            <div class="spinner-wrap"><mat-spinner diameter="28" /></div>
          }
        </div>

        @if (report(); as r) {
          <div class="foot">
            <p class="faint" style="font-size: 12.5px">Showing {{ r.items.length }} of {{ r.total }} rows</p>
            @if (pages() > 1) {
              <div class="pager">
                <button type="button" class="btn btn-outline btn-sm" [disabled]="page() <= 1" (click)="go(page() - 1)">Previous</button>
                <span class="faint" style="font-size: 12.5px">Page {{ page() }} of {{ pages() }}</span>
                <button type="button" class="btn btn-outline btn-sm" [disabled]="page() >= pages()" (click)="go(page() + 1)">Next</button>
              </div>
            }
          </div>
        }

        <div class="card-tint"><strong>Correcting a record</strong> opens check-in, check-out and break fields with a required reason. The old and new values are kept, and the employee is notified. Days with no record (Absent, On Leave) come from the calendar and cannot be corrected here.</div>
      } @else {
        <div class="filters">
          <div class="search"><app-icon name="search" [size]="15" /><input class="input" [formControl]="liveSearch" placeholder="Search employee" aria-label="Search" /></div>
          <select class="input sel" [formControl]="liveDepartment" aria-label="Department">
            <option [ngValue]="null">All departments</option>
            @for (d of departments(); track d.id) { <option [ngValue]="d.id">{{ d.name }}</option> }
          </select>
        </div>
        <div class="card" style="overflow: hidden">
          @if (live(); as l) {
            <div class="table-scroll">
              <table class="tbl">
                <thead><tr><th>Employee</th><th>Department</th><th>Check in</th><th>Status</th><th>Worked so far</th><th>Break</th></tr></thead>
                <tbody>
                  @for (r of l.rows; track r.employeeId) {
                    <tr>
                      <td><div class="who"><app-avatar [name]="r.employeeName" [size]="26" />{{ r.employeeName }}</div></td>
                      <td>{{ r.department }}</td>
                      <td>{{ r.checkInUtc | istTime }}</td>
                      <td><app-status-badge [status]="r.state" /></td>
                      <td>{{ r.state === 'Working' || r.state === 'OnBreak' || r.state === 'CheckedOut' ? duration(r.workedMinutes) : '—' }}</td>
                      <td>{{ r.checkInUtc ? duration(r.breakMinutes) : '—' }}</td>
                    </tr>
                  } @empty { <tr><td colspan="6"><div class="empty">No employees match</div></td></tr> }
                </tbody>
              </table>
            </div>
          } @else { <div class="spinner-wrap"><mat-spinner diameter="28" /></div> }
        </div>
      }
    </div>
  `,
  styles: [`
    .filters { display: flex; gap: 10px; flex-wrap: wrap; align-items: center; }
    .d { width: 170px; }
    .export { margin-left: auto; }
    .sel { width: auto; min-width: 170px; }
    .search { position: relative; flex: 1; min-width: 220px; }
    .search app-icon { position: absolute; left: 12px; top: 50%; transform: translateY(-50%); color: var(--faint); }
    .search .input { padding-left: 36px; }
    .who { display: flex; align-items: center; gap: 10px; }
    .flag { display: inline-flex; align-items: center; justify-content: center; width: 16px; height: 16px; border-radius: 50%; background: #FEF3C7; color: #B45309; font-size: 11px; font-weight: 700; margin-left: 6px; }
    .corrected { font-size: 11px; color: var(--faint); margin-left: 8px; }
    .foot { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 10px; }
    .pager { display: flex; align-items: center; gap: 12px; }
  `]
})
export class HrAttendanceComponent {
  private readonly api = inject(AttendanceService);
  private readonly employeesApi = inject(EmployeesService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);

  protected readonly statuses = STATUSES;
  protected readonly duration = formatDuration;
  protected readonly tab = signal<'report' | 'live'>('report');

  protected readonly employees = signal<Employee[]>([]);
  protected readonly departments = signal<Department[]>([]);

  // report
  private readonly today = todayIst();
  protected readonly from = new FormControl<Date | null>(fromIsoDate(this.today.slice(0, 8) + '01'));
  protected readonly to = new FormControl<Date | null>(fromIsoDate(this.today));
  protected readonly employee = new FormControl<number | null>(null);
  protected readonly status = new FormControl<AttendanceStatus | null>(null);
  protected readonly report = signal<{ items: AttendanceReportRow[]; total: number } | null>(null);
  protected readonly loadingReport = signal(false);
  protected readonly exporting = signal(false);
  protected readonly rangeError = signal<string | null>(null);
  protected readonly page = signal(1);
  protected readonly pages = () => Math.max(1, Math.ceil((this.report()?.total ?? 0) / PAGE_SIZE));

  // live
  protected readonly liveSearch = new FormControl('', { nonNullable: true });
  protected readonly liveDepartment = new FormControl<number | null>(null);
  protected readonly live = signal<LiveAttendance | null>(null);

  constructor() {
    inject(PageHeaderService).set('Attendance');
    this.employeesApi.list({ pageSize: 100 }).subscribe(r => this.employees.set(r.items.filter(e => e.role !== 'Admin')));
    this.employeesApi.departments().subscribe(d => this.departments.set(d));

    combineLatest([
      this.from.valueChanges.pipe(startWith(this.from.value)), this.to.valueChanges.pipe(startWith(this.to.value)),
      this.employee.valueChanges.pipe(startWith(null)), this.status.valueChanges.pipe(startWith(null))
    ]).pipe(debounceTime(150), takeUntilDestroyed()).subscribe(() => { this.page.set(1); this.loadReport(); });

    combineLatest([
      this.liveSearch.valueChanges.pipe(startWith(''), debounceTime(300), distinctUntilChanged()),
      this.liveDepartment.valueChanges.pipe(startWith(null), distinctUntilChanged())
    ]).pipe(takeUntilDestroyed()).subscribe(() => this.loadLive());
  }

  protected openLive(): void { this.tab.set('live'); this.loadLive(); }
  protected go(page: number): void { this.page.set(page); this.loadReport(); }

  private loadReport(): void {
    const from = this.from.value, to = this.to.value;
    this.rangeError.set(null);
    if (!from || !to) return;
    if (to < from) { this.rangeError.set('The end date must be on or after the start date.'); return; }
    if ((to.getTime() - from.getTime()) / 86_400_000 >= 93) { this.rangeError.set('Choose a range of at most 93 days.'); return; }

    this.loadingReport.set(true);
    this.api.report({ from: toIsoDate(from), to: toIsoDate(to), employeeId: this.employee.value, status: this.status.value, page: this.page(), pageSize: PAGE_SIZE }).subscribe({
      next: r => { this.report.set({ items: r.items, total: r.total }); this.loadingReport.set(false); },
      error: err => { this.loadingReport.set(false); this.notify.error(toApiError(err).detail); }
    });
  }

  /** Downloads every row for the current filters (not just the visible page) as a CSV file. */
  protected export(): void {
    const from = this.from.value, to = this.to.value;
    if (!from || !to || this.exporting()) return;
    this.exporting.set(true);
    const range = { from: toIsoDate(from), to: toIsoDate(to) };
    this.api.exportReport({ ...range, employeeId: this.employee.value, status: this.status.value }).subscribe({
      next: blob => { saveBlob(blob, `attendance_${range.from}_to_${range.to}.csv`); this.exporting.set(false); },
      error: err => { this.exporting.set(false); this.notify.error(toApiError(err).detail); }
    });
  }

  private loadLive(): void {
    this.api.live(this.liveSearch.value.trim(), this.liveDepartment.value).subscribe({
      next: l => this.live.set(l),
      error: err => this.notify.error(toApiError(err).detail)
    });
  }

  protected correct(row: AttendanceReportRow): void {
    this.dialog.open(CorrectionDialogComponent, { data: { recordId: row.recordId } }).afterClosed().subscribe(changed => { if (changed) this.loadReport(); });
  }
}
