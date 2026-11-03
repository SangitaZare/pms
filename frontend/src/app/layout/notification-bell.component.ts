import { Component, inject, signal, viewChild } from '@angular/core';
import { MatMenuModule, MatMenuTrigger } from '@angular/material/menu';
import { Router } from '@angular/router';
import { AppNotification } from '../core/api.models';
import { NotificationsService } from '../core/notifications.service';
import { IconComponent } from '../shared/icon.component';
import { notificationVisual } from '../shared/notification-visual';
import { PIPES } from '../shared/pipes';

/** The bell in the top bar: unread count, a dropdown of recent notifications, mark as read, and a link to the full list. */
@Component({
  selector: 'app-notification-bell',
  imports: [MatMenuModule, IconComponent, PIPES],
  template: `
    <button type="button" class="bell" [matMenuTriggerFor]="menu" (menuOpened)="load()" aria-label="Notifications">
      <app-icon name="bell" [size]="19" />
      @if (service.unread() > 0) {
        <span class="count">{{ service.unread() > 99 ? '99+' : service.unread() }}</span>
      }
    </button>

    <mat-menu #menu="matMenu" class="bell-menu" xPosition="before">
      <div class="panel" (click)="$event.stopPropagation()" (keydown)="$event.stopPropagation()" tabindex="-1">
        <div class="head">
          <span class="title">Notifications</span>
          @if (service.unread() > 0) {
            <button type="button" class="link" (click)="markAll()">Mark all as read</button>
          }
        </div>

        @if (loading()) {
          <p class="empty">Loading…</p>
        } @else if (items().length === 0) {
          <p class="empty">No notifications yet</p>
        } @else {
          @for (n of items(); track n.id) {
            <button type="button" class="item" [class.unread]="!n.isRead" (click)="open(n)">
              <span class="icon" [style.background]="visual(n).bg" [style.color]="visual(n).fg"><app-icon [name]="visual(n).icon" [size]="16" /></span>
              <span class="text">
                <span class="msg">{{ n.message }}</span>
                <span class="when">{{ n.createdAtUtc | timeAgo }}</span>
              </span>
              @if (!n.isRead) { <span class="dot"></span> }
            </button>
          }
        }

        <button type="button" class="all" (click)="viewAll()">View all notifications</button>
      </div>
    </mat-menu>
  `,
  styles: [`
    .bell { position: relative; display: inline-flex; align-items: center; justify-content: center; width: 38px; height: 38px;
            border: 0; background: transparent; border-radius: 8px; color: #475569; cursor: pointer; }
    .bell:hover { background: #F1F5F9; }
    .count { position: absolute; top: 3px; right: 2px; min-width: 17px; height: 17px; padding: 0 4px; border-radius: 999px;
             background: #DC2626; color: #fff; font-size: 10.5px; font-weight: 700; display: flex; align-items: center; justify-content: center; }
    .panel { width: 360px; max-width: calc(100vw - 32px); outline: none; }
    .head { display: flex; justify-content: space-between; align-items: center; padding: 14px 16px; border-bottom: 1px solid #F1F5F9; }
    .title { font-size: 14px; font-weight: 700; }
    .item { display: flex; gap: 12px; width: 100%; text-align: left; border: 0; background: #fff; padding: 12px 16px; cursor: pointer;
            border-bottom: 1px solid #F1F5F9; align-items: flex-start; font-family: inherit; }
    .item:hover { background: #F8FAFC; }
    .item.unread { background: #F8FAFF; }
    .icon { width: 32px; height: 32px; border-radius: 8px; display: flex; align-items: center; justify-content: center; flex-shrink: 0; }
    .text { flex: 1; display: flex; flex-direction: column; gap: 3px; min-width: 0; }
    .msg { font-size: 13px; font-weight: 600; color: #0F172A; line-height: 1.35; }
    .when { font-size: 11.5px; color: #94A3B8; }
    .dot { width: 8px; height: 8px; border-radius: 50%; background: #4F46E5; margin-top: 6px; flex-shrink: 0; }
    .empty { padding: 28px 16px; text-align: center; color: #94A3B8; font-size: 13px; }
    .all { width: 100%; border: 0; background: #fff; padding: 12px; font-size: 13px; font-weight: 600; color: #4F46E5; cursor: pointer; font-family: inherit; }
    .all:hover { background: #F8FAFC; }
  `]
})
export class NotificationBellComponent {
  protected readonly service = inject(NotificationsService);
  private readonly router = inject(Router);
  private readonly trigger = viewChild.required(MatMenuTrigger);

  protected readonly items = signal<AppNotification[]>([]);
  protected readonly loading = signal(false);
  protected readonly visual = (n: AppNotification) => notificationVisual(n.type);

  protected load(): void {
    this.loading.set(this.items().length === 0);
    this.service.list(1, 6).subscribe({
      next: page => { this.items.set(page.items); this.loading.set(false); },
      error: () => this.loading.set(false)
    });
    this.service.refreshCount();
  }

  protected open(n: AppNotification): void {
    this.service.markRead(n).subscribe();
    this.items.update(list => list.map(x => (x.id === n.id ? { ...x, isRead: true } : x)));
    this.trigger().closeMenu();
    if (n.link) this.router.navigateByUrl(n.link);
  }

  protected markAll(): void {
    this.service.markAllRead().subscribe(() => this.items.update(list => list.map(x => ({ ...x, isRead: true }))));
  }

  protected viewAll(): void {
    this.trigger().closeMenu();
    this.router.navigate(['/notifications']);
  }
}
