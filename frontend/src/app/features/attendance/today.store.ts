import { Injectable, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { TodayAttendance } from '../../core/api.models';
import { AttendanceService } from '../../core/attendance.service';

/**
 * The employee's day, shared by every screen that shows it. The server owns the clock: each response says what time
 * the server thinks it is, so the live timer keeps running from there and closing the browser never loses time.
 */
@Injectable({ providedIn: 'root' })
export class TodayStore {
  private readonly api = inject(AttendanceService);

  readonly today = signal<TodayAttendance | null>(null);
  /** The browser time at which `today` was received; the live timer counts forward from here. */
  readonly loadedAt = signal(Date.now());
  readonly failed = signal(false);

  load(): Observable<TodayAttendance> {
    return this.api.today().pipe(tap(t => this.set(t)));
  }

  /** Runs an action (check in, break, check out) and keeps whatever the server answers. */
  run(action: Observable<TodayAttendance>): Observable<TodayAttendance> {
    return action.pipe(tap(t => this.set(t)));
  }

  refresh(): void {
    this.load().subscribe({ next: () => this.failed.set(false), error: () => this.failed.set(true) });
  }

  private set(t: TodayAttendance): void {
    this.today.set(t);
    this.loadedAt.set(Date.now());
  }
}
