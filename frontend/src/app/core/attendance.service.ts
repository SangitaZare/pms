import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, from, switchMap, throwError } from 'rxjs';
import {
  AttendanceDetail, AttendanceReportRow, AttendanceStatus, BreakType, CorrectAttendanceRequest, LateSummary, LiveAttendance, Paged,
  TodayAttendance, Timesheet
} from './api.models';

@Injectable({ providedIn: 'root' })
export class AttendanceService {
  private readonly http = inject(HttpClient);

  // ---- the employee's own day ----
  today(): Observable<TodayAttendance> { return this.http.get<TodayAttendance>('/api/attendance/today'); }
  checkIn(): Observable<TodayAttendance> { return this.http.post<TodayAttendance>('/api/attendance/check-in', {}); }
  startBreak(type: BreakType): Observable<TodayAttendance> { return this.http.post<TodayAttendance>('/api/attendance/breaks/start', { type }); }
  endBreak(): Observable<TodayAttendance> { return this.http.post<TodayAttendance>('/api/attendance/breaks/end', {}); }
  checkOut(confirmShortDay = false): Observable<TodayAttendance> { return this.http.post<TodayAttendance>('/api/attendance/check-out', { confirmShortDay }); }
  timesheet(month: string): Observable<Timesheet> { return this.http.get<Timesheet>('/api/attendance/my', { params: { month } }); }

  // ---- HR and Admin ----
  live(search?: string, departmentId?: number | null): Observable<LiveAttendance> {
    let params = new HttpParams();
    if (search) params = params.set('search', search);
    if (departmentId) params = params.set('departmentId', departmentId);
    return this.http.get<LiveAttendance>('/api/attendance/live', { params });
  }

  report(query: { from: string; to: string; employeeId?: number | null; status?: AttendanceStatus | null; lateOnly?: boolean; page?: number; pageSize?: number }): Observable<Paged<AttendanceReportRow>> {
    let params = new HttpParams().set('from', query.from).set('to', query.to)
      .set('page', query.page ?? 1).set('pageSize', query.pageSize ?? 50);
    if (query.employeeId) params = params.set('employeeId', query.employeeId);
    if (query.status) params = params.set('status', query.status);
    if (query.lateOnly) params = params.set('lateOnly', true);
    return this.http.get<Paged<AttendanceReportRow>>('/api/attendance/report', { params });
  }

  /** The report as a CSV file: the same filters as report(), every matching row. */
  exportReport(query: { from: string; to: string; employeeId?: number | null; status?: AttendanceStatus | null; lateOnly?: boolean }): Observable<Blob> {
    let params = new HttpParams().set('from', query.from).set('to', query.to);
    if (query.employeeId) params = params.set('employeeId', query.employeeId);
    if (query.status) params = params.set('status', query.status);
    if (query.lateOnly) params = params.set('lateOnly', true);
    return this.http.get('/api/attendance/export', { params, responseType: 'blob' }).pipe(
      // A failed download arrives as a Blob; read it back into the API's problem JSON so the usual error handling works.
      catchError((err: unknown) => err instanceof HttpErrorResponse && err.error instanceof Blob
        ? from(err.error.text()).pipe(switchMap(text => throwError(() => new HttpErrorResponse({
            status: err.status, statusText: err.statusText, url: err.url ?? undefined, error: parseJson(text)
          }))))
        : throwError(() => err)));
  }

  /** Days worked and late arrivals per employee for a month ("yyyy-MM"), most late first. */
  lateSummary(month: string): Observable<LateSummary> { return this.http.get<LateSummary>('/api/attendance/late-summary', { params: { month } }); }

  detail(id: number): Observable<AttendanceDetail> { return this.http.get<AttendanceDetail>(`/api/attendance/${id}`); }

  correct(id: number, request: CorrectAttendanceRequest): Observable<AttendanceDetail> {
    return this.http.put<AttendanceDetail>(`/api/attendance/${id}/correction`, request);
  }
}

function parseJson(text: string): unknown {
  try { return JSON.parse(text); } catch { return null; }
}
