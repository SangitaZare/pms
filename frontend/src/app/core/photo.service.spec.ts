import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { PhotoError, PhotoService } from './photo.service';

describe('PhotoService', () => {
  let http: HttpTestingController;
  let photos: PhotoService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    photos = TestBed.inject(PhotoService);
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:picture');
  });

  afterEach(() => vi.restoreAllMocks());

  it('fetches a picture once for the same person and version', () => {
    const got: (string | null)[] = [];
    photos.url(5, 100).subscribe(u => got.push(u));
    photos.url(5, 100).subscribe(u => got.push(u));

    const req = http.expectOne('/api/employees/5/photo');
    expect(req.request.responseType).toBe('blob');
    req.flush(new Blob(['x']));

    expect(got).toEqual(['blob:picture', 'blob:picture']);
    http.verify();
  });

  it('fetches again when the version changes', () => {
    photos.url(5, 100).subscribe();
    http.expectOne('/api/employees/5/photo').flush(new Blob(['x']));

    photos.url(5, 101).subscribe();
    http.expectOne('/api/employees/5/photo').flush(new Blob(['y']));
  });

  it('gives null, and tries again next time, when the picture cannot be loaded', () => {
    const got: (string | null)[] = [];
    photos.url(5, 100).subscribe(u => got.push(u));
    http.expectOne('/api/employees/5/photo').error(new ProgressEvent('error'), { status: 404, statusText: 'Not Found' });
    expect(got).toEqual([null]);

    photos.url(5, 100).subscribe();
    http.expectOne('/api/employees/5/photo').flush(new Blob(['x']));
  });

  it('uploads as a multipart field called file and returns the new version', () => {
    let version: number | null | undefined;
    photos.upload(7, new Blob(['jpg'], { type: 'image/jpeg' })).subscribe(v => (version = v));

    const req = http.expectOne('/api/employees/7/photo');
    expect(req.request.method).toBe('PUT');
    expect((req.request.body as FormData).get('file')).toBeInstanceOf(Blob);
    req.flush({ photoVersion: 1234 });
    expect(version).toBe(1234);
  });

  it('removes a picture', () => {
    photos.remove(7).subscribe();
    const req = http.expectOne('/api/employees/7/photo');
    expect(req.request.method).toBe('DELETE');
    req.flush(null, { status: 204, statusText: 'No Content' });
  });

  it('refuses a file that is not a JPG, PNG or WebP', async () => {
    const gif = new File(['GIF89a'], 'a.gif', { type: 'image/gif' });
    await expect(photos.prepare(gif)).rejects.toBeInstanceOf(PhotoError);
  });

  it('refuses a huge file before reading it', async () => {
    const huge = new File([''], 'big.jpg', { type: 'image/jpeg' });
    Object.defineProperty(huge, 'size', { value: 16 * 1024 * 1024 });
    await expect(photos.prepare(huge)).rejects.toThrow(/too large/);
  });

  it('says so when the browser cannot read the picture', async () => {
    vi.stubGlobal('createImageBitmap', () => Promise.reject(new Error('bad')));
    try {
      await expect(photos.prepare(new File(['junk'], 'a.jpg', { type: 'image/jpeg' }))).rejects.toThrow(/could not be read/);
    } finally {
      vi.unstubAllGlobals();
    }
  });
});
