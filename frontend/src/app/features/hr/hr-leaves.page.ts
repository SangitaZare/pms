import { Component, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { LeaveRequest, LeaveStatus } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { LeavesService } from '../../core/leaves.service';
import { NotifyService } from '../../core/notify.service';
import { PageHeaderService } from '../../layout/page-header.service';
import { AvatarComponent } from '../../shared/avatar.component';
import { PIPES } from '../../shared/pipes';
import { StatusBadgeComponent } from '../../shared/status-badge.component';
import { LeaveDecisions } from './leave-decisions.service';

const PAGE_SIZE = 15;

@Component({
  selector: 'app-hr-leaves',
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
                  <p class="strong" style="font-size: 13.5px">{{ r.employeeName }} <span class="badge b-slate" style="margin-left: 6px">{{ r.leaveType }}</span>
                    @if (tab() === 'all') { <app-status-badge [status]="r.status" /> }</p>
                  <p class="muted" style="font-size: 12.5px; margin-top: 4px">
                    {{ r.fromDate | dateRange: r.toDate }} &middot; {{ r.isHalfDay ? 'half day (' + (r.halfDaySession === 'FirstHalf' ? 'first half' : 'second half') + ')' : r.totalDays + (r.totalDays === 1 ? ' day' : ' days') }} &middot; "{{ r.reason }}"
                  </p>
                  @if (r.status !== 'Pending' && r.reviewedBy) {
                    <p class="faint" style="font-size: 12px; margin-top: 4px">
                      {{ r.status === 'Cancelled' ? 'Cancelled' : r.status }} by {{ r.reviewedBy }}@if (r.reviewComment) { : "{{ r.reviewComment }}" }
                    </p>
                  }
                </div>
              </div>
              <div class="buttons">
                @if (r.status === 'Pending') {
                  <button type="button" class="btn btn-sm btn-approve" [disabled]="busy() === r.id" (click)="approve(r)">Approve</button>
                  <button type="button" class="btn btn-sm btn-reject" [disabled]="busy() === r.id" (click)="reject(r)">Reject</button>
                } @else if (r.canRevoke) {
                  <button type="button" class="btn btn-sm btn-outline" [disabled]="busy() === r.id" (click)="revoke(r)">Revoke</button>
                }
              </div>
            </div>
          } @empty {
            <div class="card empty">{{ tab() === 'pending' ? 'Nothing is waiting for approval.' : 'No leave requests found.' }}</div>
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
    .buttons { display: flex; gap: 8px; }
  `]
})
export class HrLeavesComponent {
  private readonly api = inject(LeavesService);
  private readonly decisions = inject(LeaveDecisions);
  private readonly notify = inject(NotifyService);

  protected readonly tab = signal<'pending' | 'all'>('pending');
  protected readonly statusFilter = new FormControl<LeaveStatus | null>(null);
  protected readonly items = signal<LeaveRequest[]>([]);
  protected readonly total = signal(0);
  protected readonly pendingTotal = signal<number | null>(null);
  protected readonly page = signal(1);
  protected readonly loaded = signal(false);
  protected readonly loadingMore = signal(false);
  protected readonly busy = signal<number | null>(null);
  protected readonly hasMore = computed(() => this.items().length < this.total());

  constructor() {
    inject(PageHeaderService).set('Leave approvals');
    this.reload();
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

  protected approve(r: LeaveRequest): void {
    this.busy.set(r.id);
    this.decisions.approve(r).subscribe({
      next: () => { this.busy.set(null); this.notify.success(`${r.employeeName}'s leave approved`); this.reload(); },
      error: err => { this.busy.set(null); this.notify.error(toApiError(err).detail); this.reload(); }
    });
  }

  protected reject(r: LeaveRequest): void {
    this.decisions.reject(r).subscribe({
      next: () => { this.notify.success(`${r.employeeName}'s leave rejected`); this.reload(); },
      error: err => { this.notify.error(toApiError(err).detail); this.reload(); }
    });
  }

  protected revoke(r: LeaveRequest): void {
    this.decisions.revoke(r).subscribe({
      next: () => { this.notify.success('Leave cancelled and the days returned'); this.reload(); },
      error: err => { this.notify.error(toApiError(err).detail); this.reload(); }
    });
  }
}
