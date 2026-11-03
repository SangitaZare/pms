import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CreateEmployeeResponse, Department, Employee, Paged, ResetPasswordResponse, SaveEmployeeRequest, WorkSettings } from './api.models';

@Injectable({ providedIn: 'root' })
export class EmployeesService {
  private readonly http = inject(HttpClient);

  departments(): Observable<Department[]> { return this.http.get<Department[]>('/api/departments'); }

  list(query: { search?: string; departmentId?: number | null; status?: 'Active' | 'Inactive' | ''; page?: number; pageSize?: number }): Observable<Paged<Employee>> {
    let params = new HttpParams().set('page', query.page ?? 1).set('pageSize', query.pageSize ?? 20);
    if (query.search) params = params.set('search', query.search);
    if (query.departmentId) params = params.set('departmentId', query.departmentId);
    if (query.status) params = params.set('status', query.status);
    return this.http.get<Paged<Employee>>('/api/employees', { params });
  }

  get(id: number): Observable<Employee> { return this.http.get<Employee>(`/api/employees/${id}`); }
  create(body: SaveEmployeeRequest): Observable<CreateEmployeeResponse> { return this.http.post<CreateEmployeeResponse>('/api/employees', body); }
  update(id: number, body: SaveEmployeeRequest): Observable<Employee> { return this.http.put<Employee>(`/api/employees/${id}`, body); }
  setStatus(id: number, isActive: boolean): Observable<Employee> { return this.http.patch<Employee>(`/api/employees/${id}/status`, { isActive }); }
  resetPassword(id: number): Observable<ResetPasswordResponse> { return this.http.post<ResetPasswordResponse>(`/api/employees/${id}/reset-password`, {}); }
  unlock(id: number): Observable<Employee> { return this.http.post<Employee>(`/api/employees/${id}/unlock`, {}); }
}

@Injectable({ providedIn: 'root' })
export class SettingsService {
  private readonly http = inject(HttpClient);

  get(): Observable<WorkSettings> { return this.http.get<WorkSettings>('/api/settings'); }
  update(body: WorkSettings): Observable<WorkSettings> { return this.http.put<WorkSettings>('/api/settings', body); }
}
