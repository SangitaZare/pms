import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CalendarEvent, CalendarItem, CalendarItemKind, SaveCalendarEventRequest } from './api.models';

@Injectable({ providedIn: 'root' })
export class CalendarService {
  private readonly http = inject(HttpClient);

  items(from: string, to: string): Observable<CalendarItem[]> {
    return this.http.get<CalendarItem[]>('/api/calendar', { params: { from, to } });
  }

  upcoming(take = 5, kind?: CalendarItemKind): Observable<CalendarItem[]> {
    let params = new HttpParams().set('take', take);
    if (kind) params = params.set('kind', kind);
    return this.http.get<CalendarItem[]>('/api/calendar/upcoming', { params });
  }

  create(body: SaveCalendarEventRequest): Observable<CalendarEvent> { return this.http.post<CalendarEvent>('/api/calendar/events', body); }
  update(id: number, body: SaveCalendarEventRequest): Observable<CalendarEvent> { return this.http.put<CalendarEvent>(`/api/calendar/events/${id}`, body); }
  delete(id: number): Observable<void> { return this.http.delete<void>(`/api/calendar/events/${id}`); }
}
