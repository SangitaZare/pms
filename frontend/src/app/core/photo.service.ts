import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, shareReplay } from 'rxjs';

export const PHOTO_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
/** Pictures are shrunk to this many pixels on the longest side before upload. */
export const PHOTO_MAX_SIDE = 512;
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

  /** Checks the chosen file and shrinks it to a small JPEG, so a phone photo of several megabytes still uploads quickly. */
  async prepare(file: File): Promise<Blob> {
    if (!PHOTO_TYPES.includes(file.type)) throw new PhotoError('Choose a JPG, PNG or WebP picture.');
    if (file.size > PHOTO_MAX_INPUT_BYTES) throw new PhotoError('That picture is too large. Choose one under 15 MB.');

    let bitmap: ImageBitmap;
    try {
      bitmap = await createImageBitmap(file);
    } catch {
      throw new PhotoError('That file could not be read as a picture.');
    }

    try {
      const scale = Math.min(1, PHOTO_MAX_SIDE / Math.max(bitmap.width, bitmap.height));
      const canvas = document.createElement('canvas');
      canvas.width = Math.max(1, Math.round(bitmap.width * scale));
      canvas.height = Math.max(1, Math.round(bitmap.height * scale));
      const context = canvas.getContext('2d');
      if (!context) throw new PhotoError('This browser cannot prepare the picture.');
      context.fillStyle = '#fff'; // transparent areas of a PNG would otherwise turn black in a JPEG
      context.fillRect(0, 0, canvas.width, canvas.height);
      context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);

      const blob = await new Promise<Blob | null>(resolve => canvas.toBlob(resolve, 'image/jpeg', 0.85));
      if (!blob) throw new PhotoError('This browser cannot prepare the picture.');
      return blob;
    } finally {
      bitmap.close();
    }
  }
}
