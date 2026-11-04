import { Component, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { filter, switchMap } from 'rxjs';
import { CorrectionRequest, CorrectionRequestStatus } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { CorrectionRequestsService } from '../../core/correction-requests.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { AvatarComponent } from '../../shared/avatar.component';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { formatDate, formatTime } from '../../shared/dates';
import { PIPES } from '../../shared/pipes';
import { StatusBadgeComponent } from '../../shared/status-badge.component';

const PAGE_SIZE = 15;

/** HR and Admin decide the correction requests employees (and HR) have made for their own days. */
@Component({
  selector: 'app-hr-corrections',
  imports: [ReactiveFormsModule, MatProgressSpinnerModule, AvatarComponent, StatusBadgeComponent, PIPES],
  template: `
    <div class="page">
      <div class="top">
        <div class="tabs">
          <button type="button" class="tab" [class.tab-active]="tab() === 'pending'" (click)="setTab('pending')">Pending @if (pendingTotal() !== null) { ({{ pendingTotal() }}) }</button>
          <button type="button" class="tab" [class.tab-active]="tab() === 'all'" (click)="setTab('all')">All requests</button>
        </div>
        @if (tab() === 'all') {
          <select class="input sel" [formControl]="statusFilter" aria-label="Status" (change)="reload()">
            <option [ngValue]="null">All statuses</option>
            <option value="Pending">Pending</option><option value="Approved">Approved</option>
            <option value="Rejected">Rejected</option><option value="Cancelled">Cancelled</option>
          </select>
        }
      </div>

      @if (loaded()) {
        <div class="stack" style="gap: 12px">
          @for (r of items(); track r.id) {
            <div class="card req">
              <div class="info">
                <app-avatar [name]="r.employeeName" [size]="38" />
                <div style="min-width: 0">
                  <p class="strong" style="font-size: 13.5px">{{ r.employeeName }}
                    <span class="badge b-slate" style="margin-left: 6px">{{ r.workDate | weekdayDate }}</span>
                    @if (tab() === 'all') { <app-status-badge [status]="r.status" /> }</p>
                  <p class="times">
                    <span><span class="faint">Recorded&nbsp;</span>{{ recorded(r) }}</span>
                    <span class="arrow" aria-hidden="true">&rarr;</span>
                    <span><span class="faint">Asked for&nbsp;</span><strong>{{ asked(r) }}</strong></span>
                  </p>
                  <p class="muted" style="font-size: 12.5px; margin-top: 4px">"{{ r.reason }}"</p>
                  @if (r.status !== 'Pending' && r.reviewedBy) {
                    <p class="faint" style="font-size: 12px; margin-top: 4px">
                      {{ r.status }} by {{ r.reviewedBy }}@if (r.reviewComment) {: "{{ r.reviewComment }}"}
                    </p>
                  }
                </div>
              </div>
              <div class="buttons">
                @if (r.status === 'Pending') {
                  @if (isMine(r)) {
                    <span class="faint own">Your own request: another HR or an Admin decides.</span>
                  } @else {
                    <button type="button" class="btn btn-sm btn-approve" [disabled]="busy() === r.id" (click)="approve(r)">Approve</button>
                    <button type="button" class="btn btn-sm btn-reject" [disabled]="busy() === r.id" (click)="reject(r)">Reject</button>
                  }
                }
              </div>
            </div>
          } @empty {
            <div class="card empty">{{ tab() === 'pending' ? 'No correction requests are waiting.' : 'No correction requests found.' }}</div>
          }
        </div>

        @if (hasMore()) {
          <div style="text-align: center">
            <button type="button" class="btn btn-outline btn-sm" [disabled]="loadingMore()" (click)="more()">
              @if (loadingMore()) { <mat-spinner diameter="14" /> } Load more
            </button>
          </div>
        }
      } @else {
        <div class="spinner-wrap"><mat-spinner diameter="28" /></div>
      }
    </div>
  `,
  styles: [`
    .top { display: flex; justify-content: space-between; align-items: flex-end; gap: 12px; flex-wrap: wrap; }
    .top .tabs { flex: 1; }
    .sel { width: auto; min-width: 170px; margin-bottom: 6px; }
    .req { padding: 18px 22px; display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .info { display: flex; gap: 14px; align-items: center; min-width: 0; flex: 1; }
    .times { font-size: 13px; margin-top: 4px; display: flex; flex-wrap: wrap; gap: 4px 10px; align-items: center; }
    .arrow { color: var(--faint); }
    .buttons { display: flex; gap: 8px; align-items: center; }
    .own { font-size: 12.5px; max-width: 220px; }
  `]
})
export class HrCorrectionsComponent {
  private readonly api = inject(CorrectionRequestsService);
  private readonly confirm = inject(ConfirmService);
  private readonly notify = inject(NotifyService);
  private readonly me = inject(AuthService).user;

  protected readonly tab = signal<'pending' | 'all'>('pending');
  protected readonly statusFilter = new FormControl<CorrectionRequestStatus | null>(null);
  protected readonly items = signal<CorrectionRequest[]>([]);
  protected readonly total = signal(0);
  protected readonly pendingTotal = signal<number | null>(null);
  protected readonly page = signal(1);
  protected readonly loaded = signal(false);
  protected readonly loadingMore = signal(false);
  protected readonly busy = signal<number | null>(null);
  protected readonly hasMore = computed(() => this.items().length < this.total());

  constructor() {
    inject(PageHeaderService).set('Correction requests');
    this.reload();
  }

  protected isMine(r: CorrectionRequest): boolean { return r.employeeId === this.me()?.employeeId; }

  protected recorded(r: CorrectionRequest): string {
    return `${formatTime(r.originalCheckInUtc)} to ${r.originalCheckOutUtc ? formatTime(r.originalCheckOutUtc) : 'no check-out'}`;
  }

  protected asked(r: CorrectionRequest): string {
    return `${formatTime(r.requestedCheckInUtc)} to ${formatTime(r.requestedCheckOutUtc)}`;
  }

  protected setTab(tab: 'pending' | 'all'): void {
    if (this.tab() === tab) return;
    this.tab.set(tab);
    this.reload();
  }

  protected reload(): void {
    this.page.set(1);
    this.loaded.set(false);
    this.fetch(false);
    // The Pending tab always shows how many are waiting, whichever tab is open.
    this.api.list({ status: 'Pending', pageSize: 1 }).subscribe({ next: r => this.pendingTotal.set(r.total), error: () => undefined });
  }

  protected more(): void {
    this.loadingMore.set(true);
    this.page.update(p => p + 1);
    this.fetch(true);
  }

  private fetch(append: boolean): void {
    const status = this.tab() === 'pending' ? 'Pending' : this.statusFilter.value;
    this.api.list({ status, page: this.page(), pageSize: PAGE_SIZE }).subscribe({
      next: r => {
        this.items.set(append ? [...this.items(), ...r.items] : r.items);
        this.total.set(r.total);
        this.loaded.set(true);
        this.loadingMore.set(false);
      },
      error: err => { this.loaded.set(true); this.loadingMore.set(false); this.notify.error(toApiError(err).detail); }
    });
  }

  /** Approving changes the employee's recorded day, so HR confirms first (and may add a comment). */
  protected approve(r: CorrectionRequest): void {
    this.confirm.ask({
      title: 'Approve this correction?',
      message: `${r.employeeName}'s attendance on ${formatDate(r.workDate)} will change to ${this.asked(r)}. Their breaks stay as recorded, and the change is kept in the day's history. ${r.employeeName} is notified.`,
      confirmLabel: 'Approve', inputLabel: 'Comment (optional)'
    }).pipe(filter((text): text is string => text !== null), switchMap(text => { this.busy.set(r.id); return this.api.approve(r.id, text); }))
      .subscribe({
        next: () => { this.busy.set(null); this.notify.success(`${r.employeeName}'s attendance corrected`); this.reload(); },
        error: err => { this.busy.set(null); this.notify.error(toApiError(err).detail); this.reload(); }
      });
  }

  /** The reason is required, and the employee will read it. */
  protected reject(r: CorrectionRequest): void {
    this.confirm.ask({
      title: 'Reject this request?',
      message: `${r.employeeName}'s request for ${formatDate(r.workDate)} will be rejected and the day stays as recorded. ${r.employeeName} is notified with your comment.`,
      confirmLabel: 'Reject', tone: 'danger', inputLabel: 'Comment for the employee', inputRequired: true, inputPlaceholder: 'The door log shows you left at 5 PM'
    }).pipe(filter((text): text is string => text !== null), switchMap(text => { this.busy.set(r.id); return this.api.reject(r.id, text); }))
      .subscribe({
        next: () => { this.busy.set(null); this.notify.success(`${r.employeeName}'s request rejected`); this.reload(); },
        error: err => { this.busy.set(null); this.notify.error(toApiError(err).detail); this.reload(); }
      });
  }
}
