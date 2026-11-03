import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { EmployeeDashboard, HrDashboard } from './api.models';

@Injectable({ providedIn: 'root' })
export class DashboardService {
  private readonly http = inject(HttpClient);

  employee(): Observable<EmployeeDashboard> { return this.http.get<EmployeeDashboard>('/api/dashboard/employee'); }

  hr(search?: string, departmentId?: number | null): Observable<HrDashboard> {
    let params = new HttpParams();
    if (search) params = params.set('search', search);
    if (departmentId) params = params.set('departmentId', departmentId);
    return this.http.get<HrDashboard>('/api/dashboard/hr', { params });
  }
}
