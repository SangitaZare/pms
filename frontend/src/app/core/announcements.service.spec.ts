import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';
import { AnnouncementsService } from './announcements.service';

describe('AnnouncementsService', () => {
  let http: HttpTestingController;
  let api: AnnouncementsService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    api = TestBed.inject(AnnouncementsService);
  });

  it('lists with no filters by default', () => {
    api.list().subscribe();

    const req = http.expectOne(r => r.url === '/api/announcements');
    expect(req.request.method).toBe('GET');
    expect(req.request.params.keys()).toEqual([]);
    req.flush([]);
  });

  it('asks for a few, or for expired ones too', () => {
    api.list({ take: 3 }).subscribe();
    api.list({ includeExpired: true }).subscribe();

    const [first, second] = http.match(r => r.url === '/api/announcements');
    expect(first.request.params.get('take')).toBe('3');
    expect(first.request.params.has('includeExpired')).toBe(false);
    expect(second.request.params.get('includeExpired')).toBe('true');
    first.flush([]);
    second.flush([]);
  });

  it('posts, edits and deletes at the right addresses', () => {
    const body = { title: 'Office closed', body: 'Friday', isPinned: false, expiresOn: null };

    api.create(body).subscribe();
    expect(http.expectOne('/api/announcements').request.method).toBe('POST');

    api.update(7, body).subscribe();
    const put = http.expectOne('/api/announcements/7');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual(body);

    api.delete(7).subscribe();
    expect(http.expectOne('/api/announcements/7').request.method).toBe('DELETE');
  });
});
