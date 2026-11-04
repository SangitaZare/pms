import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CorrectionRequest, CorrectionRequestStatus, CreateCorrectionRequest, Paged } from './api.models';

@Injectable({ providedIn: 'root' })
export class CorrectionRequestsService {
  private readonly http = inject(HttpClient);

  // ---- employee (and HR, for their own days) ----
  create(body: CreateCorrectionRequest): Observable<CorrectionRequest> { return this.http.post<CorrectionRequest>('/api/correction-requests', body); }
  mine(): Observable<CorrectionRequest[]> { return this.http.get<CorrectionRequest[]>('/api/correction-requests/my'); }
  cancel(id: number): Observable<CorrectionRequest> { return this.http.post<CorrectionRequest>(`/api/correction-requests/${id}/cancel`, {}); }

  // ---- HR and Admin ----
  list(query: { status?: CorrectionRequestStatus | null; page?: number; pageSize?: number } = {}): Observable<Paged<CorrectionRequest>> {
    let params = new HttpParams().set('page', query.page ?? 1).set('pageSize', query.pageSize ?? 15);
    if (query.status) params = params.set('status', query.status);
    return this.http.get<Paged<CorrectionRequest>>('/api/correction-requests', { params });
  }
  approve(id: number, comment?: string): Observable<CorrectionRequest> { return this.http.post<CorrectionRequest>(`/api/correction-requests/${id}/approve`, { comment: comment || null }); }
  reject(id: number, comment: string): Observable<CorrectionRequest> { return this.http.post<CorrectionRequest>(`/api/correction-requests/${id}/reject`, { comment }); }
}
