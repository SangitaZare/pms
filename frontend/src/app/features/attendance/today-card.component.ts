import { Component, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Observable, interval, timer } from 'rxjs';
import { BreakType, TodayAttendance } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { AttendanceService } from '../../core/attendance.service';
import { NotifyService } from '../../core/notify.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { formatClock, formatDuration, formatTime } from '../../shared/dates';
import { PIPES } from '../../shared/pipes';
import { TodayStore } from './today.store';

const BREAKS: { type: BreakType; label: string; hint: string }[] = [
  { type: 'Lunch', label: 'Lunch', hint: 'up to 45 min' },
  { type: 'Tea', label: 'Tea', hint: 'up to 15 min' },
  { type: 'Personal', label: 'Personal', hint: 'no limit' }
];

/**
 * Today at a glance: status, a live work timer that pauses on breaks, progress to the daily target, the expected
 * leave time, and the one set of buttons that fits the moment (Check In, Start Break, End Break, Check Out).
 */
@Component({
  selector: 'app-today-card',
  imports: [MatMenuModule, MatProgressSpinnerModule, PIPES],
  template: `
    @if (t(); as d) {
      <div class="card wrap" [class.compact]="variant() === 'compact'">
        <div class="left">
          <span class="pill" [class]="'b-' + pill().tone"><span class="dot"></span>{{ pill().label }}</span>
          @if (d.isLate) { <span class="late" title="You checked in after the late-arrival time">Late</span> }
          <div class="timer">{{ clock(worked()) }}</div>

          @if (variant() === 'full') {
            @if (d.state === 'Working' || d.state === 'OnBreak') {
              <p class="line">{{ duration(worked() / 60) }} of {{ duration(d.requiredMinutes) }} worked &middot; checked in at {{ d.checkInUtc | istTime }}</p>
              <p class="leave-at">Expected leave time: {{ leaveAt() }}</p>
            } @else if (d.state === 'CheckedOut') {
              <p class="line">{{ duration(d.workedMinutes) }} worked &middot; in {{ d.checkInUtc | istTime }}, out {{ d.checkOutUtc | istTime }}</p>
            } @else if (d.state === 'MissedCheckout') {
              <p class="line warn">You did not check out. HR will correct your check-out time.</p>
            } @else {
              <p class="line">{{ idleMessage() }}</p>
            }
          }
        </div>

        @if (variant() === 'compact') {
          <div class="facts">
            <div><p class="k">CHECK IN</p><p class="v">{{ d.checkInUtc | istTime }}</p></div>
            <div><p class="k">BREAK TIME</p><p class="v">{{ duration(breakMinutes()) }}</p></div>
            <div><p class="k">WORKED TODAY</p><p class="v">{{ duration(worked() / 60) }}</p></div>
            @if (d.state === 'Working' || d.state === 'OnBreak') {
              <div><p class="k">LEAVE AT</p><p class="v">{{ leaveAt() }}</p></div>
            }
          </div>
        } @else if (d.state === 'Working' || d.state === 'OnBreak' || d.state === 'CheckedOut') {
          <div class="progress">
            <div class="bar"><div class="fill" [style.width.%]="progress() * 100"></div></div>
            <p class="remain">
              @if (d.state === 'CheckedOut') { Day finished } @else if (remaining() > 0) { {{ duration(remaining() / 60) }} remaining to reach {{ duration(d.requiredMinutes) }} } @else { Target reached }
            </p>
          </div>
        }

        <div class="actions">
          @switch (d.state) {
            @case ('NotCheckedIn') {
              <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="checkIn()">
                @if (busy()) { <mat-spinner diameter="16" /> } Check In
              </button>
            }
            @case ('Working') {
              <button type="button" class="btn btn-outline" [disabled]="busy()" [matMenuTriggerFor]="breakMenu">Start Break</button>
              <button type="button" class="btn btn-dark" [disabled]="busy()" (click)="checkOut()">Check Out</button>
            }
            @case ('OnBreak') {
              <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="endBreak()">End Break</button>
              <button type="button" class="btn btn-dark" [disabled]="busy()" (click)="checkOut()">Check Out</button>
            }
          }
        </div>
      </div>

      @if (d.state === 'OnBreak' && onBreak(); as b) {
        <div class="break-note" [class.over]="b.over">
          <strong>{{ b.type }} break</strong> &middot; {{ duration(b.minutes) }}
          @if (b.limit) { of {{ b.limit }} min }
          @if (b.over) { &middot; You are over the limit. This will be flagged for HR. }
        </div>
      }

      <mat-menu #breakMenu="matMenu">
        @for (option of breakOptions; track option.type) {
          <button mat-menu-item (click)="startBreak(option.type)"><span>{{ option.label }}</span>&nbsp;<span class="faint" style="font-size: 12px">{{ option.hint }}</span></button>
        }
      </mat-menu>
    } @else {
      <div class="card" style="padding: 26px"><div class="spinner-wrap" style="padding: 12px"><mat-spinner diameter="28" /></div></div>
    }
  `,
  styles: [`
    .wrap { padding: 26px; display: flex; flex-wrap: wrap; gap: 28px; justify-content: space-between; align-items: center; }
    .wrap.compact { padding: 22px 26px; gap: 22px; }
    .left { min-width: 220px; }
    .pill { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; font-weight: 600; padding: 4px 10px; border-radius: 999px; margin-bottom: 12px; }
    .late { display: inline-flex; font-size: 11px; font-weight: 700; color: #B45309; background: #FEF3C7; border-radius: 999px; padding: 4px 10px; margin: 0 0 12px 8px; }
    .dot { width: 7px; height: 7px; border-radius: 50%; background: currentColor; }
    .timer { font-size: 42px; font-weight: 800; line-height: 1; letter-spacing: -0.5px; font-variant-numeric: tabular-nums; }
    .compact .timer { font-size: 30px; }
    .compact .pill { margin-bottom: 10px; }
    .line { font-size: 13px; color: var(--muted); margin-top: 10px; }
    .line.warn { color: #B91C1C; }
    .leave-at { font-size: 13px; color: var(--primary-dark); font-weight: 600; margin-top: 4px; }
    .progress { flex: 1; min-width: 220px; max-width: 320px; }
    .bar { height: 8px; background: var(--divider); border-radius: 999px; overflow: hidden; }
    .fill { height: 100%; background: var(--primary); transition: width .6s ease; }
    .remain { font-size: 12px; color: var(--faint); margin-top: 6px; }
    .facts { display: flex; gap: 28px; flex-wrap: wrap; }
    .k { font-size: 11.5px; color: var(--faint); font-weight: 600; margin-bottom: 4px; }
    .v { font-size: 14px; font-weight: 600; font-variant-numeric: tabular-nums; }
    .actions { display: flex; gap: 10px; flex-wrap: wrap; }
    .break-note { background: #FFFBEB; border: 1px solid #FDE68A; color: #92400E; border-radius: 10px; padding: 10px 14px; font-size: 13px; margin-top: -10px; }
    .break-note.over { background: #FEF2F2; border-color: #FECACA; color: #991B1B; }
    @media (max-width: 700px) { .timer { font-size: 34px; } .actions { width: 100%; } .actions .btn { flex: 1; } }
  `]
})
export class TodayCardComponent {
  private readonly attendance = inject(AttendanceService);
  private readonly store = inject(TodayStore);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);

  readonly variant = input<'full' | 'compact'>('full');
  /** Tells the page something changed, so it can reload the week, balances and so on. */
  readonly changed = output<void>();

  protected readonly breakOptions = BREAKS;
  protected readonly t = this.store.today;
  protected readonly busy = signal(false);
  protected readonly now = signal(Date.now());

  protected readonly clock = formatClock;
  protected readonly duration = formatDuration;

  /** Seconds since the server's answer arrived. */
  private readonly elapsed = computed(() => Math.max(0, (this.now() - this.store.loadedAt()) / 1000));

  protected readonly worked = computed(() => {
    const d = this.t();
    if (!d) return 0;
    // Only while Working does the timer run; a break pauses it, and a finished day is fixed.
    return d.state === 'Working' ? d.workedSeconds + this.elapsed() : d.workedSeconds;
  });

  protected readonly remaining = computed(() => Math.max(0, (this.t()?.requiredMinutes ?? 0) * 60 - this.worked()));
  protected readonly progress = computed(() => {
    const required = (this.t()?.requiredMinutes ?? 0) * 60;
    return required > 0 ? Math.min(1, this.worked() / required) : 0;
  });

  /** When the target will be reached if they keep working from now; it moves later while a break runs. */
  protected readonly leaveAt = computed(() => {
    const d = this.t();
    if (!d) return '';
    const nowMs = Date.parse(d.serverNowUtc) + this.elapsed() * 1000;
    return formatTime(new Date(nowMs + this.remaining() * 1000).toISOString());
  });

  protected readonly breakMinutes = computed(() => {
    const d = this.t();
    if (!d) return 0;
    const running = d.breaks.find(b => b.isRunning);
    const finished = d.breaks.filter(b => !b.isRunning).reduce((sum, b) => sum + b.minutes, 0);
    return finished + (running ? Math.floor(this.runningSeconds(running.startUtc, d) / 60) : 0);
  });

  protected readonly onBreak = computed(() => {
    const d = this.t();
    const running = d?.breaks.find(b => b.isRunning);
    if (!d || !running) return null;
    const minutes = Math.floor(this.runningSeconds(running.startUtc, d) / 60);
    return { type: running.type, minutes, limit: running.limitMinutes, over: running.limitMinutes !== null && minutes > running.limitMinutes };
  });

  protected readonly pill = computed<{ label: string; tone: string }>(() => {
    const d = this.t();
    switch (d?.state) {
      case 'Working': return { label: 'Working', tone: 'green' };
      case 'OnBreak': return { label: 'On break', tone: 'amber' };
      case 'CheckedOut': return { label: 'Checked out', tone: 'slate' };
      case 'MissedCheckout': return { label: 'Missed checkout', tone: 'red' };
      default:
        if (d?.onLeaveToday) return { label: 'On leave', tone: 'indigo' };
        if (d?.isNonWorkingDay) return { label: 'Day off', tone: 'slate' };
        return { label: 'Not checked in', tone: 'slate' };
    }
  });

  protected readonly idleMessage = computed(() => {
    const d = this.t();
    if (d?.onLeaveToday) return 'You are on approved leave today. You can still check in if you work.';
    if (d?.isNonWorkingDay) return 'Today is a weekend or holiday. Any work is recorded as an Extra Day.';
    if (d?.hasHalfDayLeave) return 'You have half-day leave today, so the target is half a day.';
    return 'Check in to start your day.';
  });

  constructor() {
    interval(1000).pipe(takeUntilDestroyed()).subscribe(() => this.now.set(Date.now()));
    // Re-sync with the server every minute (also picks up a day closed overnight).
    timer(60_000, 60_000).pipe(takeUntilDestroyed()).subscribe(() => this.store.refresh());
    this.store.refresh();
  }

  private runningSeconds(startUtc: string, d: TodayAttendance): number {
    return Math.max(0, (Date.parse(d.serverNowUtc) - Date.parse(startUtc)) / 1000 + this.elapsed());
  }

  protected checkIn(): void { this.act(this.attendance.checkIn(), 'Checked in. Have a good day!'); }
  protected endBreak(): void { this.act(this.attendance.endBreak(), 'Welcome back. Your work timer is running again.'); }
  protected startBreak(type: BreakType): void { this.act(this.attendance.startBreak(type), `${type} break started. Your work timer is paused.`); }

  protected checkOut(): void {
    this.busy.set(true);
    this.store.run(this.attendance.checkOut(false)).subscribe({
      next: () => this.finished('Checked out. See you tomorrow!'),
      error: err => {
        const e = toApiError(err);
        if (e.code !== 'confirmation_required') return this.failed(e.detail);

        // Leaving before the target: the server supplies the exact question, and nothing is saved until the user agrees.
        this.confirm.ask({ title: 'Check out early?', message: e.detail, confirmLabel: 'Check out anyway', tone: 'danger' }).subscribe(answer => {
          if (answer === null) return this.busy.set(false);
          this.store.run(this.attendance.checkOut(true)).subscribe({
            next: () => this.finished('Checked out.'),
            error: err2 => this.failed(toApiError(err2).detail)
          });
        });
      }
    });
  }

  private act(request: Observable<TodayAttendance>, message: string): void {
    this.busy.set(true);
    this.store.run(request).subscribe({ next: () => this.finished(message), error: err => this.failed(toApiError(err).detail) });
  }

  private finished(message: string): void {
    this.busy.set(false);
    this.notify.success(message);
    this.changed.emit();
  }

  private failed(message: string): void {
    this.busy.set(false);
    this.notify.error(message);
    this.store.refresh();   // the screen may be out of date (another tab, a closed day), so show the truth
  }
}
