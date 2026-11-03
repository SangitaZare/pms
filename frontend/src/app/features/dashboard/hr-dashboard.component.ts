import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { combineLatest, debounceTime, distinctUntilChanged, startWith, timer } from 'rxjs';
import { Department, HrDashboard, LeaveRequest } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { DashboardService } from '../../core/dashboard.service';
import { EmployeesService } from '../../core/employees.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { AvatarComponent } from '../../shared/avatar.component';
import { formatDuration } from '../../shared/dates';
import { IconComponent } from '../../shared/icon.component';
import { PIPES } from '../../shared/pipes';
import { StatusBadgeComponent } from '../../shared/status-badge.component';
import { TodayCardComponent } from '../attendance/today-card.component';
import { LeaveDecisions } from '../hr/leave-decisions.service';

@Component({
  selector: 'app-hr-dashboard',
  imports: [ReactiveFormsModule, RouterLink, MatProgressSpinnerModule, AvatarComponent, IconComponent, StatusBadgeComponent, TodayCardComponent, PIPES],
  template: `
    <div class="page">
      @if (isHr) { <app-today-card variant="compact" /> }

      @if (data(); as d) {
        <div class="tiles">
          <div class="card tile"><p class="tl">Active employees</p><p class="tv">{{ d.tiles.activeEmployees }}</p></div>
          <div class="card tile"><p class="tl">Checked in</p><p class="tv" style="color: #16A34A">{{ d.tiles.checkedIn }}</p></div>
          <div class="card tile"><p class="tl">On break</p><p class="tv" style="color: #D97706">{{ d.tiles.onBreak }}</p></div>
          <div class="card tile"><p class="tl">On leave</p><p class="tv" style="color: #4338CA">{{ d.tiles.onLeave }}</p></div>
          <div class="card tile"><p class="tl">Not checked in</p><p class="tv" [style.color]="d.tiles.isNonWorkingDay ? '#94A3B8' : '#DC2626'">{{ d.tiles.notCheckedIn }}</p></div>
          <div class="card tile"><p class="tl">Pending approvals</p><p class="tv">{{ d.tiles.pendingLeaveRequests }}</p></div>
        </div>
        @if (d.tiles.isNonWorkingDay) { <div class="card-tint">Today is a weekend or holiday, so nobody is counted as missing.</div> }

        <div class="row row-start">
          <div class="card grow" style="flex: 1.6; min-width: 420px; overflow: hidden">
            <div class="head">
              <p class="title">Live attendance</p>
              <div class="filters">
                <select class="input small" [formControl]="department" aria-label="Department">
                  <option [ngValue]="null">All departments</option>
                  @for (dep of departments(); track dep.id) { <option [ngValue]="dep.id">{{ dep.name }}</option> }
                </select>
                <div class="search"><app-icon name="search" [size]="14" /><input class="input small" [formControl]="search" placeholder="Search employee" aria-label="Search employee" /></div>
              </div>
            </div>
            <div class="table-scroll">
              <table class="tbl">
                <thead><tr><th>Employee</th><th>Check in</th><th>Status</th><th>Worked so far</th><th>Break</th></tr></thead>
                <tbody>
                  @for (r of d.liveAttendance; track r.employeeId) {
                    <tr>
                      <td><div class="who"><app-avatar [name]="r.employeeName" [size]="28" />{{ r.employeeName }}</div></td>
                      <td>{{ r.checkInUtc | istTime }}</td>
                      <td><app-status-badge [status]="r.state" /></td>
                      <td>{{ r.state === 'Working' || r.state === 'OnBreak' || r.state === 'CheckedOut' ? duration(r.workedMinutes) : '—' }}</td>
                      <td>{{ r.checkInUtc ? duration(r.breakMinutes) : '—' }}</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="5"><div class="empty">No employees match</div></td></tr>
                  }
                </tbody>
              </table>
            </div>
          </div>

          <div class="stack grow" style="flex: 1; min-width: 300px">
            <div class="card card-pad">
              <div class="between"><p class="title">Pending leave requests</p><a class="link" routerLink="/hr/leaves">View all</a></div>
              @for (r of d.pendingRequests; track r.id) {
                <div class="pending">
                  <p class="strong" style="font-size: 13px">{{ r.employeeName }}</p>
                  <p class="faint" style="font-size: 12px; margin: 2px 0 9px">{{ r.leaveType }} &middot; {{ r.fromDate | dateRange: r.toDate }} &middot; {{ r.isHalfDay ? 'half day' : r.totalDays + (r.totalDays === 1 ? ' day' : ' days') }}</p>
                  <div style="display: flex; gap: 8px">
                    <button type="button" class="btn btn-sm btn-approve" [disabled]="busy() === r.id" (click)="approve(r)">Approve</button>
                    <button type="button" class="btn btn-sm btn-reject" [disabled]="busy() === r.id" (click)="reject(r)">Reject</button>
                  </div>
                </div>
              } @empty { <p class="faint" style="font-size: 13px; margin-top: 10px">Nothing waiting for approval.</p> }
            </div>

            <div class="card card-pad">
              <div class="between">
                <p class="title">On leave</p>
                <div class="seg">
                  <button type="button" [class.on]="!week()" (click)="week.set(false)">Today</button>
                  <button type="button" [class.on]="week()" (click)="week.set(true)">This week</button>
                </div>
              </div>
              @for (l of onLeave(); track $index) {
                <div class="person"><span>{{ l.employeeName }}</span><span class="faint">{{ l.leaveType }}@if (week()) { &middot; {{ l.from | dateRange: l.to }} }</span></div>
              } @empty { <p class="faint" style="font-size: 13px; margin-top: 10px">{{ week() ? 'Nobody is on leave this week.' : 'Nobody is on leave today.' }}</p> }
            </div>
          </div>
        </div>

        <div class="row row-start">
          <div class="card card-pad grow">
            <p class="title" style="margin-bottom: 12px">Upcoming holidays &amp; events</p>
            @for (h of d.upcomingHolidays; track h.id) {
              <div class="person"><span>{{ h.title }}</span><span class="faint">{{ h.start | dayMonth }} &middot; {{ h.kind }}</span></div>
            } @empty { <p class="faint" style="font-size: 13px">None coming up.</p> }
          </div>
          <div class="card card-pad grow">
            <p class="title" style="margin-bottom: 12px">Birthdays (next 30 days)</p>
            @for (b of d.upcomingBirthdays; track b.employeeId) {
              <div class="person"><span>{{ b.title }}</span><span class="faint">{{ b.start | dayMonth }}</span></div>
            } @empty { <p class="faint" style="font-size: 13px">None coming up.</p> }
          </div>
          <div class="card card-pad grow">
            <p class="title" style="margin-bottom: 12px">Work anniversaries</p>
            @for (a of d.upcomingAnniversaries; track a.employeeId) {
              <div class="person"><span>{{ a.title }} <span class="faint">&middot; {{ a.subtitle }}</span></span><span class="faint">{{ a.start | dayMonth }}</span></div>
            } @empty { <p class="faint" style="font-size: 13px">None coming up.</p> }
          </div>
        </div>
      } @else if (!failed()) {
        <div class="spinner-wrap"><mat-spinner diameter="32" /></div>
      } @else {
        <div class="card empty">Could not load the dashboard. <button class="link" (click)="load()">Try again</button></div>
      }
    </div>
  `,
  styles: [`
    .tiles { display: flex; gap: 14px; flex-wrap: wrap; }
    .tile { flex: 1; min-width: 130px; padding: 16px; }
    .tl { font-size: 11.5px; color: var(--muted); margin-bottom: 6px; font-weight: 600; }
    .tv { font-size: 22px; font-weight: 700; }
    .head { padding: 16px 20px; display: flex; justify-content: space-between; align-items: center; border-bottom: 1px solid var(--divider); gap: 10px; flex-wrap: wrap; }
    .filters { display: flex; gap: 8px; flex-wrap: wrap; }
    .small { font-size: 12.5px; padding: 7px 12px; width: auto; border-radius: 7px; border-color: #E2E8F0; }
    .search { position: relative; }
    .search app-icon { position: absolute; left: 10px; top: 50%; transform: translateY(-50%); color: var(--faint); }
    .search .small { padding-left: 30px; width: 190px; }
    .who { display: flex; align-items: center; gap: 10px; }
    .between { display: flex; justify-content: space-between; align-items: center; margin-bottom: 4px; }
    .pending { padding: 12px 0; border-bottom: 1px solid var(--divider); }
    .pending:last-child { border-bottom: 0; padding-bottom: 0; }
    .person { display: flex; justify-content: space-between; gap: 10px; padding: 7px 0; font-size: 13px; }
    .seg { display: flex; background: var(--bg); border-radius: 8px; padding: 2px; }
    .seg button { border: 0; background: none; padding: 4px 10px; border-radius: 6px; font-size: 12px; font-weight: 600; color: var(--muted); cursor: pointer; font-family: inherit; }
    .seg button.on { background: #fff; color: var(--primary-dark); box-shadow: 0 1px 2px rgba(15, 23, 42, .08); }
  `]
})
export class HrDashboardComponent {
  private readonly api = inject(DashboardService);
  private readonly employees = inject(EmployeesService);
  private readonly decisions = inject(LeaveDecisions);
  private readonly notify = inject(NotifyService);
  private readonly auth = inject(AuthService);

  protected readonly isHr = this.auth.role() === 'HR';
  protected readonly data = signal<HrDashboard | null>(null);
  protected readonly failed = signal(false);
  protected readonly busy = signal<number | null>(null);
  protected readonly week = signal(false);
  protected readonly departments = signal<Department[]>([]);
  protected readonly duration = formatDuration;

  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly department = new FormControl<number | null>(null);

  protected readonly onLeave = computed(() => (this.week() ? this.data()?.onLeaveThisWeek : this.data()?.onLeaveToday) ?? []);

  constructor() {
    inject(PageHeaderService).set('HR Dashboard', longDate());
    this.employees.departments().subscribe(d => this.departments.set(d));

    // The live table narrows as filters change; everything also refreshes every minute.
    combineLatest([
      this.search.valueChanges.pipe(startWith(''), debounceTime(300), distinctUntilChanged()),
      this.department.valueChanges.pipe(startWith(null), distinctUntilChanged())
    ]).pipe(takeUntilDestroyed()).subscribe(() => this.load());
    timer(60_000, 60_000).pipe(takeUntilDestroyed()).subscribe(() => this.load());
  }

  protected load(): void {
    this.api.hr(this.search.value.trim(), this.department.value).subscribe({
      next: d => { this.data.set(d); this.failed.set(false); },
      error: err => { this.failed.set(true); this.notify.error(toApiError(err).detail); }
    });
  }

  protected approve(r: LeaveRequest): void {
    this.busy.set(r.id);
    this.decisions.approve(r).subscribe({
      next: () => { this.busy.set(null); this.notify.success(`${r.employeeName}'s leave approved`); this.load(); },
      error: err => { this.busy.set(null); this.notify.error(toApiError(err).detail); this.load(); }
    });
  }

  protected reject(r: LeaveRequest): void {
    this.decisions.reject(r).subscribe({
      next: () => { this.notify.success(`${r.employeeName}'s leave rejected`); this.load(); },
      error: err => { this.notify.error(toApiError(err).detail); this.load(); }
    });
  }
}

function longDate(now = new Date()): string {
  return new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Kolkata', weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }).format(now);
}
