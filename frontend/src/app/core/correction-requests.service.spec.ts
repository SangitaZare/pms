import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';
import { CorrectionRequestsService } from './correction-requests.service';

describe('CorrectionRequestsService', () => {
  let http: HttpTestingController;
  let api: CorrectionRequestsService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    api = TestBed.inject(CorrectionRequestsService);
  });

  it('sends a request with the record, the two times and the reason', () => {
    const body = { attendanceRecordId: 5, checkIn: '2026-11-02T09:30:00+05:30', checkOut: '2026-11-02T18:30:00+05:30', reason: 'Forgot to check out' };

    api.create(body).subscribe();

    const req = http.expectOne('/api/correction-requests');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(body);
  });

  it('loads my own requests and cancels one', () => {
    api.mine().subscribe();
    expect(http.expectOne('/api/correction-requests/my').request.method).toBe('GET');

    api.cancel(7).subscribe();
    expect(http.expectOne('/api/correction-requests/7/cancel').request.method).toBe('POST');
  });

  it('lists a page of requests with the status when one is chosen', () => {
    api.list({ status: 'Pending', page: 2, pageSize: 5 }).subscribe();

    const req = http.expectOne(r => r.url === '/api/correction-requests');
    expect(req.request.params.get('status')).toBe('Pending');
    expect(req.request.params.get('page')).toBe('2');
    expect(req.request.params.get('pageSize')).toBe('5');
  });

  it('lists every status, 15 at a time, by default', () => {
    api.list().subscribe();

    const req = http.expectOne(r => r.url === '/api/correction-requests');
    expect(req.request.params.has('status')).toBe(false);
    expect(req.request.params.get('page')).toBe('1');
    expect(req.request.params.get('pageSize')).toBe('15');
  });

  it('approves with an optional comment and rejects with one', () => {
    api.approve(3).subscribe();
    const approve = http.expectOne('/api/correction-requests/3/approve');
    expect(approve.request.method).toBe('POST');
    expect(approve.request.body).toEqual({ comment: null });

    api.approve(3, 'Checked the door log').subscribe();
    expect(http.expectOne('/api/correction-requests/3/approve').request.body).toEqual({ comment: 'Checked the door log' });

    api.reject(3, 'Left at 5 PM').subscribe();
    const reject = http.expectOne('/api/correction-requests/3/reject');
    expect(reject.request.body).toEqual({ comment: 'Left at 5 PM' });
  });
});
