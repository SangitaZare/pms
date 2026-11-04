import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Announcement, EmployeeDashboard } from '../../core/api.models';
import { AnnouncementsService } from '../../core/announcements.service';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { DashboardService } from '../../core/dashboard.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { formatDuration, fromIsoDate } from '../../shared/dates';
import { PIPES } from '../../shared/pipes';
import { StatusBadgeComponent } from '../../shared/status-badge.component';
import { TodayCardComponent } from '../attendance/today-card.component';
import { TodayStore } from '../attendance/today.store';

const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];

@Component({
  selector: 'app-employee-dashboard',
  imports: [RouterLink, MatProgressSpinnerModule, TodayCardComponent, StatusBadgeComponent, PIPES],
  template: `
    <div class="page">
      <app-today-card (changed)="load()" />

      @if (news().length) {
        <div class="card">
          <div class="head"><p class="title">Announcements</p><a class="link" routerLink="/announcements">View all</a></div>
          @for (a of news(); track a.id) {
            <a class="req news" routerLink="/announcements">
              <div class="news-text">
                <p class="strong" style="font-size: 13.5px">@if (a.isPinned) { <span class="pin">Pinned</span> } {{ a.title }}</p>
                <p class="faint excerpt">{{ a.body }}</p>
              </div>
              <span class="faint" style="font-size: 12.5px; white-space: nowrap">{{ a.createdAtUtc | istDayMonth }}</span>
            </a>
          }
        </div>
      }

      @if (data(); as d) {
        <div class="row">
          <div class="card card-pad grow">
            <p class="stat-label">This week</p>
            <p class="stat-value">{{ duration(d.week.workedMinutes) }} <span class="stat-unit">/ {{ duration(d.week.targetMinutes) }}</span></p>
          </div>
          <div class="card card-pad grow">
            <p class="stat-label">Leave balance</p>
            <p class="stat-value">{{ d.totalLeaveAvailable }} <span class="stat-unit">days available</span></p>
          </div>
          <div class="card card-pad grow">
            <p class="stat-label">Pending requests</p>
            <p class="stat-value" [style.color]="d.pendingLeaveRequests ? '#D97706' : null">{{ d.pendingLeaveRequests }} <span class="stat-unit">awaiting HR</span></p>
          </div>
        </div>

        <div class="row row-start">
          <div class="card card-pad" style="flex: 1.3; min-width: 300px">
            <p class="title" style="margin-bottom: 16px">This week</p>
            <div class="bars">
              @for (day of days(); track day.date) {
                <div class="col">
                  <span class="amount">{{ day.isFuture ? '' : duration(day.minutes) }}</span>
                  <div class="track"><div class="bar" [class.today]="day.isToday" [style.height.%]="day.pct"></div></div>
                  <span class="dow" [class.now]="day.isToday">{{ day.label }}</span>
                  @if (day.note) { <span class="note">{{ day.note }}</span> }
                </div>
              }
            </div>
          </div>

          <div class="card card-pad grow">
            <p class="title" style="margin-bottom: 14px">Today's breaks</p>
            @if (breaks().length === 0) {
              <p class="faint" style="font-size: 13px">No breaks taken yet.</p>
            } @else {
              @for (b of breaks(); track b.id) {
                <div class="break">
                  <span>{{ b.type }}</span>
                  <span class="muted">{{ b.startUtc | istTime }} &ndash; {{ b.isRunning ? 'now' : (b.endUtc | istTime) }}</span>
                  <span class="strong" [style.color]="b.exceededLimit ? '#B45309' : null">{{ duration(b.minutes) }}</span>
                </div>
              }
            }
          </div>
        </div>

        <div class="row row-start">
          <div class="card card-pad" style="flex: 1.3; min-width: 300px">
            <p class="title" style="margin-bottom: 14px">Leave balance</p>
            <div class="balances">
              @for (b of d.leaveBalances; track b.leaveTypeId) {
                <div class="balance">
                  <p class="b-name">{{ b.leaveType }}</p>
                  @if (b.available === null) {
                    <p class="b-val">{{ b.used }} <span class="stat-unit">days used</span></p>
                  } @else {
                    <p class="b-val">{{ b.available }} <span class="stat-unit">/ {{ b.quota }} left</span></p>
                  }
                </div>
              }
            </div>
          </div>

          <div class="card card-pad grow">
            <p class="title" style="margin-bottom: 14px">Upcoming holidays</p>
            @for (h of d.upcomingHolidays; track h.id) {
              <div class="holiday"><span>{{ h.title }}</span><span class="faint">{{ h.start | dayMonth }}</span></div>
            } @empty {
              <p class="faint" style="font-size: 13px">No upcoming holidays.</p>
            }
          </div>
        </div>

        <div class="card">
          <div class="head"><p class="title">My recent leave requests</p><a class="link" routerLink="/leaves">View all</a></div>
          @for (r of d.recentLeaveRequests; track r.id) {
            <div class="req">
              <div>
                <p class="strong" style="font-size: 13.5px">{{ r.leaveType }} &middot; {{ r.fromDate | dateRange: r.toDate }}</p>
                <p class="faint" style="font-size: 12.5px; margin-top: 3px">{{ r.isHalfDay ? 'Half day' : r.totalDays + (r.totalDays === 1 ? ' day' : ' days') }} &middot; applied {{ r.appliedAtUtc | istDayMonth }}</p>
              </div>
              <app-status-badge [status]="r.status" />
            </div>
          } @empty {
            <div class="empty">No leave requests yet</div>
          }
        </div>
      } @else if (!failed()) {
        <div class="spinner-wrap"><mat-spinner diameter="32" /></div>
      } @else {
        <div class="card empty">Could not load your dashboard. <button class="link" (click)="load()">Try again</button></div>
      }
    </div>
  `,
  styles: [`
    .bars { display: flex; gap: 14px; align-items: flex-end; height: 150px; }
    .col { flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: flex-end; gap: 6px; height: 100%; }
    .amount { font-size: 11.5px; color: var(--muted); font-weight: 600; min-height: 14px; }
    .track { width: 100%; max-width: 44px; flex: 1; display: flex; align-items: flex-end; background: var(--bg); border-radius: 8px; overflow: hidden; }
    .bar { width: 100%; background: var(--primary); border-radius: 8px 8px 0 0; transition: height .5s ease; min-height: 0; }
    .bar.today { background: #A5B4FC; }
    .dow { font-size: 12px; color: var(--faint); font-weight: 600; }
    .dow.now { color: var(--primary-dark); }
    .note { font-size: 10.5px; color: var(--faint); margin-top: -3px; }
    .break { display: flex; justify-content: space-between; gap: 10px; padding: 10px 0; border-bottom: 1px solid var(--divider); font-size: 13px; }
    .break:last-child { border-bottom: 0; }
    .balances { display: flex; gap: 12px; flex-wrap: wrap; }
    .balance { flex: 1; min-width: 120px; background: var(--bg); border-radius: 10px; padding: 12px 14px; }
    .b-name { font-size: 12px; color: var(--muted); font-weight: 600; margin-bottom: 6px; }
    .b-val { font-size: 20px; font-weight: 700; }
    .holiday { display: flex; justify-content: space-between; padding: 8px 0; font-size: 13px; }
    .head { padding: 18px 22px; border-bottom: 1px solid var(--divider); display: flex; justify-content: space-between; align-items: center; }
    .req { padding: 14px 22px; border-bottom: 1px solid var(--divider); display: flex; justify-content: space-between; align-items: center; gap: 12px; }
    .req:last-child { border-bottom: 0; }
    a.news { color: inherit; text-decoration: none; }
    a.news:hover { background: var(--bg); }
    .news-text { min-width: 0; }
    .excerpt { font-size: 12.5px; margin-top: 3px; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; overflow-wrap: anywhere; }
    .pin { font-size: 11px; font-weight: 700; color: #4338CA; background: #E0E7FF; border-radius: 999px; padding: 1px 8px; margin-right: 6px; }
  `]
})
export class EmployeeDashboardComponent {
  private readonly api = inject(DashboardService);
  private readonly notify = inject(NotifyService);
  private readonly header = inject(PageHeaderService);
  private readonly auth = inject(AuthService);
  private readonly today = inject(TodayStore);

  protected readonly data = signal<EmployeeDashboard | null>(null);
  protected readonly failed = signal(false);
  /** The latest few announcements; the card simply does not show if there are none or they cannot be loaded. */
  protected readonly news = signal<Announcement[]>([]);
  protected readonly duration = formatDuration;

  /** The breaks come from the live Today card, so they update the moment one starts or ends. */
  protected readonly breaks = computed(() => this.today.today()?.breaks ?? []);

  protected readonly days = computed(() => {
    const week = this.data()?.week;
    if (!week) return [];
    const scale = Math.max(480, ...week.days.map(d => Math.max(d.workedMinutes, d.targetMinutes)));
    return week.days.map(d => ({
      date: d.date,
      label: WEEKDAYS[fromIsoDate(d.date).getDay()],
      minutes: d.workedMinutes,
      isToday: d.isToday,
      isFuture: d.isFuture,
      pct: Math.min(100, (d.workedMinutes / scale) * 100),
      note: d.status === 'HolidayWeekend' ? 'Holiday' : d.status === 'OnLeave' ? 'Leave' : d.status === 'Absent' ? 'Absent' : ''
    }));
  });

  constructor() {
    const first = this.auth.user()?.firstName ?? '';
    this.header.set(`${greeting()}, ${first}`, longDate());
    this.load();
    inject(AnnouncementsService).list({ take: 3 }).subscribe({ next: a => this.news.set(a), error: () => undefined });
  }

  protected load(): void {
    this.api.employee().subscribe({
      next: d => { this.data.set(d); this.failed.set(false); },
      error: err => { this.failed.set(true); this.notify.error(toApiError(err).detail); }
    });
  }
}

/** Good morning / afternoon / evening, by the hour in India. */
function greeting(now = new Date()): string {
  const hour = Number(new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Kolkata', hour: '2-digit', hour12: false }).format(now));
  return hour < 12 ? 'Good morning' : hour < 17 ? 'Good afternoon' : 'Good evening';
}

/** "Tuesday, 3 November 2026" */
function longDate(now = new Date()): string {
  return new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Kolkata', weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }).format(now);
}

