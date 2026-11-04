import { Component, computed, inject, signal } from '@angular/core';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Timesheet } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { AttendanceService } from '../../core/attendance.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { IconComponent } from '../../shared/icon.component';
import { formatDuration, fromIsoDate, monthLabel, shiftMonth, todayIst } from '../../shared/dates';
import { PIPES } from '../../shared/pipes';
import { StatusBadgeComponent } from '../../shared/status-badge.component';
import { TodayCardComponent } from './today-card.component';

@Component({
  selector: 'app-attendance',
  imports: [MatProgressSpinnerModule, IconComponent, StatusBadgeComponent, TodayCardComponent, PIPES],
  template: `
    <div class="page">
      <app-today-card variant="compact" (changed)="load()" />

      <div class="card">
        <div class="head">
          <p class="title">{{ label() }} &middot; Monthly timesheet</p>
          <div class="nav">
            <button type="button" class="step" (click)="move(-1)" aria-label="Previous month"><app-icon name="chevron-left" [size]="16" /></button>
            <button type="button" class="step" (click)="move(1)" [disabled]="isCurrent()" aria-label="Next month"><app-icon name="chevron-right" [size]="16" /></button>
            @if (!isCurrent()) { <button type="button" class="link" (click)="goToCurrent()">This month</button> }
          </div>
        </div>

        @if (sheet(); as s) {
          <div class="summary">
            <span><strong>{{ duration(s.summary.totalWorkedMinutes) }}</strong> worked</span>
            <span class="b-green badge">{{ s.summary.fullDays }} Full</span>
            @if (s.summary.shortDays) { <span class="b-amber badge">{{ s.summary.shortDays }} Short</span> }
            @if (s.summary.halfDays) { <span class="b-amber badge">{{ s.summary.halfDays }} Half</span> }
            @if (s.summary.absentDays) { <span class="b-red badge">{{ s.summary.absentDays }} Absent</span> }
            @if (s.summary.leaveDays) { <span class="b-indigo badge">{{ s.summary.leaveDays }} On leave</span> }
            @if (s.summary.missedCheckouts) { <span class="b-red badge">{{ s.summary.missedCheckouts }} Missed checkout</span> }
            @if (s.summary.extraDays) { <span class="b-blue badge">{{ s.summary.extraDays }} Extra day</span> }
          </div>

          @if (s.rows.length === 0 && !pendingToday()) {
            <div class="empty">No attendance for {{ label() }} yet</div>
          } @else {
            <div class="table-scroll">
              <table class="tbl">
                <thead><tr><th>Date</th><th>Check in</th><th>Check out</th><th>Break</th><th>Worked</th><th>Status</th></tr></thead>
                <tbody>
                  @if (pendingToday()) {
                    <tr>
                      <td>{{ today | weekdayDate }}</td><td>—</td><td>—</td><td>—</td><td>—</td>
                      <td><span class="badge b-slate">Today</span></td>
                    </tr>
                  }
                  @for (r of s.rows; track r.date) {
                    <tr [class.off]="r.status === 'HolidayWeekend'">
                      <td>{{ r.date | weekdayDate }}</td>
                      <td>{{ r.checkInUtc | istTime }}</td>
                      <td>{{ r.checkOutUtc | istTime }}</td>
                      <td>
                        {{ r.breakMinutes === null ? '—' : duration(r.breakMinutes) }}
                        @if (r.breakLimitExceeded) { <span class="flag" title="A break went over its limit">!</span> }
                      </td>
                      <td>{{ r.workedMinutes === null ? '—' : duration(r.workedMinutes) }}</td>
                      <td>
                        <app-status-badge [status]="r.status" [label]="rowLabel(r.status, r.date)" />
                        @if (r.isCorrected) { <span class="corrected" title="Corrected by HR">corrected</span> }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        } @else if (failed()) {
          <div class="empty">Could not load the timesheet. <button class="link" (click)="load()">Try again</button></div>
        } @else {
          <div class="spinner-wrap"><mat-spinner diameter="28" /></div>
        }
      </div>
    </div>
  `,
  styles: [`
    .head { padding: 20px 24px; display: flex; justify-content: space-between; align-items: center; border-bottom: 1px solid var(--divider); gap: 12px; flex-wrap: wrap; }
    .nav { display: flex; align-items: center; gap: 8px; }
    .step { display: inline-flex; border: 1px solid var(--border-strong); background: #fff; border-radius: 8px; padding: 6px; cursor: pointer; color: var(--text-2); }
    .step:hover:not(:disabled) { background: var(--bg); }
    .step:disabled { opacity: .4; cursor: not-allowed; }
    .summary { display: flex; flex-wrap: wrap; gap: 8px 12px; align-items: center; padding: 14px 24px; font-size: 13px; color: var(--muted); border-bottom: 1px solid var(--divider); }
    tr.off td { color: var(--faint); background: #FAFAFA; }
    .flag { display: inline-flex; align-items: center; justify-content: center; width: 16px; height: 16px; border-radius: 50%; background: #FEF3C7; color: #B45309; font-size: 11px; font-weight: 700; margin-left: 6px; }
    .corrected { font-size: 11px; color: var(--faint); margin-left: 8px; }
  `]
})
export class AttendanceComponent {
  private readonly api = inject(AttendanceService);
  private readonly notify = inject(NotifyService);

  private readonly currentMonth = todayIst().slice(0, 7);
  protected readonly month = signal(this.currentMonth);
  protected readonly sheet = signal<Timesheet | null>(null);
  protected readonly failed = signal(false);
  protected readonly duration = formatDuration;
  protected readonly today = todayIst();

  /** The API leaves today out until a record exists; show it as an open row so the current month starts at today. */
  protected readonly pendingToday = computed(() => {
    const s = this.sheet();
    return this.month() === this.currentMonth && s !== null && !s.rows.some(r => r.date === this.today);
  });

  protected readonly label = computed(() => monthLabel(this.month()));
  protected readonly isCurrent = computed(() => this.month() >= this.currentMonth);

  constructor() {
    inject(PageHeaderService).set('My Attendance');
    this.load();
  }

  protected load(): void {
    this.failed.set(false);
    this.api.timesheet(this.month()).subscribe({
      next: s => this.sheet.set(s),
      error: err => { this.failed.set(true); this.notify.error(toApiError(err).detail); }
    });
  }

  protected move(by: number): void {
    this.month.set(shiftMonth(this.month(), by));
    this.sheet.set(null);
    this.load();
  }

  protected goToCurrent(): void {
    this.month.set(this.currentMonth);
    this.sheet.set(null);
    this.load();
  }

  /** The API says "Weekend" for any day off; on a weekday that is a company holiday. */
  protected rowLabel(status: string, date: string): string | null {
    if (status !== 'HolidayWeekend') return null;
    const day = fromIsoDate(date).getDay();
    return day === 0 || day === 6 ? 'Weekend' : 'Holiday';
  }
}
