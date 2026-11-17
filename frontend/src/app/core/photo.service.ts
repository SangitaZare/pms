import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, shareReplay } from 'rxjs';
import { Framing, OUTPUT, sourceRect } from '../shared/photo-framing';

export const PHOTO_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
export const PHOTO_MAX_INPUT_BYTES = 15 * 1024 * 1024;

/** A problem the person can fix, in words they can read. */
export class PhotoError extends Error {}

/**
 * Profile pictures. The picture endpoint needs the sign-in token, which an img tag cannot send, so each picture is fetched
 * through HttpClient and shown from a blob URL. The version in the key means a changed picture is fetched again and an
 * unchanged one is fetched once per page load.
 */
@Injectable({ providedIn: 'root' })
export class PhotoService {
  private readonly http = inject(HttpClient);
  private readonly cache = new Map<string, Observable<string | null>>();

  /** A URL for the picture, or null when it cannot be loaded (the avatar then shows initials). */
  url(employeeId: number, version: number): Observable<string | null> {
    const key = `${employeeId}:${version}`;
    let found = this.cache.get(key);
    if (!found) {
      found = this.http.get(`/api/employees/${employeeId}/photo`, { responseType: 'blob' }).pipe(
        map(blob => URL.createObjectURL(blob)),
        catchError(() => { this.cache.delete(key); return of(null); }),
        shareReplay(1));
      this.cache.set(key, found);
    }
    return found;
  }

  /** Uploads an already prepared picture; resolves with the new version. */
  upload(employeeId: number, picture: Blob): Observable<number | null> {
    const form = new FormData();
    form.append('file', picture, 'photo.jpg');
    return this.http.put<{ photoVersion: number | null }>(`/api/employees/${employeeId}/photo`, form).pipe(map(r => r.photoVersion));
  }

  remove(employeeId: number): Observable<void> {
    return this.http.delete<void>(`/api/employees/${employeeId}/photo`);
  }

  /** Checks the chosen file and opens it, ready to be framed. */
  async read(file: File): Promise<ImageBitmap> {
    if (!PHOTO_TYPES.includes(file.type)) throw new PhotoError('Choose a JPG, PNG or WebP picture.');
    if (file.size > PHOTO_MAX_INPUT_BYTES) throw new PhotoError('That picture is too large. Choose one under 15 MB.');
    try {
      return await createImageBitmap(file);
    } catch {
      throw new PhotoError('That file could not be read as a picture.');
    }
  }

  /** The framed part of the picture as a small square JPEG, so even a large phone photo uploads quickly. */
  async render(bitmap: ImageBitmap, framing: Framing): Promise<Blob> {
    const { sx, sy, size } = sourceRect(bitmap.width, bitmap.height, framing);
    const canvas = document.createElement('canvas');
    canvas.width = OUTPUT;
    canvas.height = OUTPUT;
    const context = canvas.getContext('2d');
    if (!context) throw new PhotoError('This browser cannot prepare the picture.');
    context.fillStyle = '#fff'; // transparent areas of a PNG would otherwise turn black in a JPEG
    context.fillRect(0, 0, OUTPUT, OUTPUT);
    context.drawImage(bitmap, sx, sy, size, size, 0, 0, OUTPUT, OUTPUT);

    const blob = await new Promise<Blob | null>(resolve => canvas.toBlob(resolve, 'image/jpeg', 0.88));
    if (!blob) throw new PhotoError('This browser cannot prepare the picture.');
    return blob;
  }
}
