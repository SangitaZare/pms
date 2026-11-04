import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { Announcement, SaveAnnouncementRequest } from './api.models';

@Injectable({ providedIn: 'root' })
export class AnnouncementsService {
  private readonly http = inject(HttpClient);

  /** Current announcements, pinned first. HR and Admin can include expired ones; for an Employee the server ignores it. */
  list(options: { take?: number; includeExpired?: boolean } = {}): Observable<Announcement[]> {
    let params = new HttpParams();
    if (options.take) params = params.set('take', options.take);
    if (options.includeExpired) params = params.set('includeExpired', true);
    return this.http.get<Announcement[]>('/api/announcements', { params });
  }

  create(body: SaveAnnouncementRequest): Observable<Announcement> { return this.http.post<Announcement>('/api/announcements', body); }
  update(id: number, body: SaveAnnouncementRequest): Observable<Announcement> { return this.http.put<Announcement>(`/api/announcements/${id}`, body); }
  delete(id: number): Observable<void> { return this.http.delete<void>(`/api/announcements/${id}`); }
}
