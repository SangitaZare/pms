import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { AppNotification, Paged } from './api.models';

/** The bell: the unread count (refreshed every 60 seconds by the shell) and the notification calls. */
@Injectable({ providedIn: 'root' })
export class NotificationsService {
  private readonly http = inject(HttpClient);

  readonly unread = signal(0);

  refreshCount(): void {
    this.http.get<{ count: number }>('/api/notifications/unread-count').subscribe({
      next: r => this.unread.set(r.count),
      error: () => { /* the bell stays as it was; the next poll tries again */ }
    });
  }

  list(page = 1, pageSize = 20, unreadOnly = false): Observable<Paged<AppNotification>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize).set('unreadOnly', unreadOnly);
    return this.http.get<Paged<AppNotification>>('/api/notifications', { params });
  }

  markRead(notification: AppNotification): Observable<AppNotification> {
    return this.http.post<AppNotification>(`/api/notifications/${notification.id}/read`, {}).pipe(
      tap(() => {
        if (!notification.isRead) this.unread.update(n => Math.max(0, n - 1));
      }));
  }

  markAllRead(): Observable<{ marked: number }> {
    return this.http.post<{ marked: number }>('/api/notifications/read-all', {}).pipe(tap(() => this.unread.set(0)));
  }
}
