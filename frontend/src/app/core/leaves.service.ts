import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  ApplyLeaveRequest, LeaveBalance, LeaveCalculation, LeaveRequest, LeaveStatus, LeaveType, Paged
} from './api.models';

@Injectable({ providedIn: 'root' })
export class LeavesService {
  private readonly http = inject(HttpClient);

  types(): Observable<LeaveType[]> { return this.http.get<LeaveType[]>('/api/leave-types'); }
  updateType(id: number, body: Omit<LeaveType, 'id' | 'code'>): Observable<LeaveType> { return this.http.put<LeaveType>(`/api/leave-types/${id}`, body); }

  balance(year?: number): Observable<{ year: number; balances: LeaveBalance[] }> {
    return this.http.get<{ year: number; balances: LeaveBalance[] }>('/api/leaves/balance', { params: year ? { year } : {} });
  }

  calculate(from: string, to: string, halfDay: boolean, leaveTypeId?: number | null): Observable<LeaveCalculation> {
    let params = new HttpParams().set('from', from).set('to', to).set('halfDay', halfDay);
    if (leaveTypeId) params = params.set('leaveTypeId', leaveTypeId);
    return this.http.get<LeaveCalculation>('/api/leaves/calculate', { params });
  }

  my(): Observable<LeaveRequest[]> { return this.http.get<LeaveRequest[]>('/api/leaves/my'); }
  apply(body: ApplyLeaveRequest): Observable<LeaveRequest> { return this.http.post<LeaveRequest>('/api/leaves', body); }
  cancel(id: number): Observable<LeaveRequest> { return this.http.post<LeaveRequest>(`/api/leaves/${id}/cancel`, {}); }

  // ---- HR and Admin ----
  list(query: { status?: LeaveStatus | null; employeeId?: number | null; page?: number; pageSize?: number }): Observable<Paged<LeaveRequest>> {
    let params = new HttpParams().set('page', query.page ?? 1).set('pageSize', query.pageSize ?? 20);
    if (query.status) params = params.set('status', query.status);
    if (query.employeeId) params = params.set('employeeId', query.employeeId);
    return this.http.get<Paged<LeaveRequest>>('/api/leaves', { params });
  }
  approve(id: number, comment?: string): Observable<LeaveRequest> { return this.http.post<LeaveRequest>(`/api/leaves/${id}/approve`, { comment: comment || null }); }
  reject(id: number, comment: string): Observable<LeaveRequest> { return this.http.post<LeaveRequest>(`/api/leaves/${id}/reject`, { comment }); }
  revoke(id: number, comment?: string): Observable<LeaveRequest> { return this.http.post<LeaveRequest>(`/api/leaves/${id}/revoke`, { comment: comment || null }); }
}
