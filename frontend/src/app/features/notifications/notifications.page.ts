import { Component, computed, inject, signal } from '@angular/core';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router } from '@angular/router';
import { AppNotification } from '../../core/api.models';
import { toApiError } from '../../core/api-error';
import { NotificationsService } from '../../core/notifications.service';
import { NotifyService } from '../../core/notify.service';
import { HeaderActionsDirective, PageHeaderService } from '../../layout/page-header.service';
import { formatDayMonth, istDateOf, todayIst } from '../../shared/dates';
import { IconComponent } from '../../shared/icon.component';
import { notificationVisual } from '../../shared/notification-visual';
import { PIPES } from '../../shared/pipes';

const PAGE_SIZE = 20;

@Component({
  selector: 'app-notifications',
  imports: [MatProgressSpinnerModule, IconComponent, HeaderActionsDirective, PIPES],
  template: `
    <ng-template appHeaderActions>
      <button type="button" class="link" style="font-size: 13px" [disabled]="service.unread() === 0" (click)="markAll()">Mark all as read</button>
    </ng-template>

    <div class="page">
      <div class="tabs">
        <button type="button" class="tab" [class.tab-active]="!unreadOnly()" (click)="setFilter(false)">All</button>
        <button type="button" class="tab" [class.tab-active]="unreadOnly()" (click)="setFilter(true)">Unread @if (service.unread() > 0) { ({{ service.unread() }}) }</button>
      </div>

      <div class="card" style="overflow: hidden">
        @if (loaded()) {
          @for (group of groups(); track group.label) {
            <p class="group">{{ group.label }}</p>
            @for (n of group.items; track n.id) {
              <button type="button" class="item" [class.unread]="!n.isRead" (click)="open(n)">
                @if (!n.isRead) { <span class="dot"></span> } @else { <span style="width: 9px; flex-shrink: 0"></span> }
                <span class="icon" [style.background]="visual(n).bg" [style.color]="visual(n).fg"><app-icon [name]="visual(n).icon" [size]="18" /></span>
                <span class="text">
                  <span class="msg" [class.read]="n.isRead">{{ n.message }}</span>
                  <span class="when">{{ when(n) }}</span>
                </span>
              </button>
            }
          } @empty {
            <div class="empty">{{ unreadOnly() ? 'You are all caught up' : 'No notifications yet' }}</div>
          }

          @if (hasMore()) {
            <div style="padding: 14px; text-align: center; border-top: 1px solid var(--divider)">
              <button type="button" class="btn btn-outline btn-sm" [disabled]="loadingMore()" (click)="more()">
                @if (loadingMore()) { <mat-spinner diameter="14" /> } Load more
              </button>
            </div>
          }
        } @else {
          <div class="spinner-wrap"><mat-spinner diameter="28" /></div>
        }
      </div>
    </div>
  `,
  styles: [`
    .group { font-size: 11.5px; font-weight: 700; color: var(--faint); letter-spacing: 0.05em; padding: 16px 22px 6px; }
    .item { display: flex; gap: 14px; width: 100%; text-align: left; border: 0; border-bottom: 1px solid var(--divider); padding: 16px 22px; background: #fff; cursor: pointer; align-items: flex-start; font-family: inherit; }
    .item:hover { background: #F8FAFC; }
    .item.unread { background: var(--primary-tint); }
    .dot { width: 9px; height: 9px; border-radius: 50%; background: var(--primary); flex-shrink: 0; margin-top: 6px; }
    .icon { width: 36px; height: 36px; border-radius: 9px; display: flex; align-items: center; justify-content: center; flex-shrink: 0; }
    .text { flex: 1; display: flex; flex-direction: column; gap: 4px; min-width: 0; }
    .msg { font-size: 13.5px; font-weight: 600; color: var(--text); line-height: 1.4; }
    .msg.read { color: var(--text-2); }
    .when { font-size: 12px; color: var(--faint); }
  `]
})
export class NotificationsComponent {
  protected readonly service = inject(NotificationsService);
  private readonly notify = inject(NotifyService);
  private readonly router = inject(Router);

  protected readonly items = signal<AppNotification[]>([]);
  protected readonly total = signal(0);
  protected readonly page = signal(1);
  protected readonly unreadOnly = signal(false);
  protected readonly loaded = signal(false);
  protected readonly loadingMore = signal(false);
  protected readonly visual = (n: AppNotification) => notificationVisual(n.type);
  protected readonly hasMore = computed(() => this.items().length < this.total());

  /** TODAY first, then EARLIER, the way the design groups them. */
  protected readonly groups = computed(() => {
    const today = todayIst();
    const list = this.items();
    const groups = [
      { label: 'TODAY', items: list.filter(n => istDateOf(n.createdAtUtc) === today) },
      { label: 'EARLIER', items: list.filter(n => istDateOf(n.createdAtUtc) !== today) }
    ];
    return groups.filter(g => g.items.length > 0);
  });

  constructor() {
    inject(PageHeaderService).set('Notifications');
    this.load(true);
    this.service.refreshCount();
  }

  protected when(n: AppNotification): string {
    return istDateOf(n.createdAtUtc) === todayIst() ? this.ago(n) : formatDayMonth(istDateOf(n.createdAtUtc));
  }

  private ago(n: AppNotification): string {
    const minutes = Math.floor((Date.now() - new Date(n.createdAtUtc).getTime()) / 60000);
    if (minutes < 1) return 'just now';
    if (minutes < 60) return `${minutes} minute${minutes === 1 ? '' : 's'} ago`;
    const hours = Math.floor(minutes / 60);
    return `${hours} hour${hours === 1 ? '' : 's'} ago`;
  }

  protected setFilter(unread: boolean): void {
    if (this.unreadOnly() === unread) return;
    this.unreadOnly.set(unread);
    this.load(true);
  }

  private load(reset: boolean): void {
    if (reset) { this.page.set(1); this.loaded.set(false); }
    this.service.list(this.page(), PAGE_SIZE, this.unreadOnly()).subscribe({
      next: result => {
        this.items.set(reset ? result.items : [...this.items(), ...result.items]);
        this.total.set(result.total);
        this.loaded.set(true);
        this.loadingMore.set(false);
      },
      error: err => { this.loaded.set(true); this.loadingMore.set(false); this.notify.error(toApiError(err).detail); }
    });
  }

  protected more(): void {
    this.loadingMore.set(true);
    this.page.update(p => p + 1);
    this.load(false);
  }

  protected open(n: AppNotification): void {
    this.service.markRead(n).subscribe();
    this.items.update(list => list.map(x => (x.id === n.id ? { ...x, isRead: true } : x)));
    if (n.link) this.router.navigateByUrl(n.link);
  }

  protected markAll(): void {
    this.service.markAllRead().subscribe({
      next: () => { this.items.update(list => list.map(x => ({ ...x, isRead: true }))); this.notify.success('All notifications marked as read'); },
      error: err => this.notify.error(toApiError(err).detail)
    });
  }
}
