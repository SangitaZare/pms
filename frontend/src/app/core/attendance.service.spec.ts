import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';
import { toApiError } from './api-error';
import { AttendanceService } from './attendance.service';

describe('AttendanceService.exportReport', () => {
  let http: HttpTestingController;
  let api: AttendanceService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    api = TestBed.inject(AttendanceService);
  });

  it('asks for the file with the same filters as the report and no paging', () => {
    api.exportReport({ from: '2026-11-01', to: '2026-11-30', employeeId: 7, status: 'Absent' }).subscribe();

    const req = http.expectOne(r => r.url === '/api/attendance/export');
    expect(req.request.params.get('from')).toBe('2026-11-01');
    expect(req.request.params.get('to')).toBe('2026-11-30');
    expect(req.request.params.get('employeeId')).toBe('7');
    expect(req.request.params.get('status')).toBe('Absent');
    expect(req.request.params.has('page')).toBe(false);
    expect(req.request.responseType).toBe('blob');
    req.flush(new Blob(['x'], { type: 'text/csv' }));
  });

  it('leaves out filters that are not set', () => {
    api.exportReport({ from: '2026-11-01', to: '2026-11-30', employeeId: null, status: null }).subscribe();

    const req = http.expectOne(r => r.url === '/api/attendance/export');
    expect(req.request.params.keys().sort()).toEqual(['from', 'to']);
    req.flush(new Blob([]));
  });

  it('turns a failed download back into the API error message', async () => {
    const result = new Promise<unknown>(resolve => api.exportReport({ from: '2026-11-01', to: '2027-06-01' }).subscribe({ error: resolve }));

    const problem = { title: 'Validation failed', detail: 'Choose a range of at most 93 days.', status: 400 };
    http.expectOne(r => r.url === '/api/attendance/export')
      .flush(new Blob([JSON.stringify(problem)], { type: 'application/problem+json' }), { status: 400, statusText: 'Bad Request' });

    const error = toApiError(await result);
    expect(error.status).toBe(400);
    expect(error.detail).toBe('Choose a range of at most 93 days.');
  });

  it('copes with an error body that is not JSON', async () => {
    const result = new Promise<unknown>(resolve => api.exportReport({ from: '2026-11-01', to: '2026-11-02' }).subscribe({ error: resolve }));

    http.expectOne(r => r.url === '/api/attendance/export').flush(new Blob(['boom']), { status: 500, statusText: 'Server Error' });

    const error = toApiError(await result);
    expect(error.status).toBe(500);
    expect(error.detail).toBe('An unexpected error occurred. Please try again.');
  });
});
