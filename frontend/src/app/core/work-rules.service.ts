import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { WorkSettings } from './api.models';

/** The company's work hours and break limits, readable by everyone (Admin edits them through SettingsService). */
@Injectable({ providedIn: 'root' })
export class WorkRulesService {
  private readonly http = inject(HttpClient);

  get(): Observable<WorkSettings> { return this.http.get<WorkSettings>('/api/work-rules'); }
}
