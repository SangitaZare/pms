import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';
import { AttendanceService } from './attendance.service';

describe('AttendanceService late arrivals', () => {
  let http: HttpTestingController;
  let api: AttendanceService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    api = TestBed.inject(AttendanceService);
  });

  it('asks for the monthly late summary', () => {
    api.lateSummary('2026-11').subscribe();

    const req = http.expectOne(r => r.url === '/api/attendance/late-summary');
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('month')).toBe('2026-11');
  });

  it('adds lateOnly to the report only when it is on', () => {
    api.report({ from: '2026-11-01', to: '2026-11-30', lateOnly: true }).subscribe();
    api.report({ from: '2026-11-01', to: '2026-11-30' }).subscribe();

    const [on, off] = http.match(r => r.url === '/api/attendance/report');
    expect(on.request.params.get('lateOnly')).toBe('true');
    expect(off.request.params.has('lateOnly')).toBe(false);
  });

  it('adds lateOnly to the export only when it is on', () => {
    api.exportReport({ from: '2026-11-01', to: '2026-11-30', lateOnly: true }).subscribe();
    api.exportReport({ from: '2026-11-01', to: '2026-11-30', lateOnly: false }).subscribe();

    const [on, off] = http.match(r => r.url === '/api/attendance/export');
    expect(on.request.params.get('lateOnly')).toBe('true');
    expect(off.request.params.has('lateOnly')).toBe(false);
  });
});
