import { Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { AuthService } from '../../core/auth.service';
import { tourSteps } from './tour-steps';
import { TourDialogComponent } from './tour.dialog';

const KEY_PREFIX = 'pms.tour.seen.';

/** Shows the welcome tour the first time someone signs in on this browser, and on request from the Help page. */
@Injectable({ providedIn: 'root' })
export class TourService {
  private readonly auth = inject(AuthService);
  private readonly dialog = inject(MatDialog);

  /** Opens the tour for the signed-in user now, whether or not they have seen it. */
  open(): void {
    const user = this.auth.user();
    if (!user) return;
    this.markSeen(user.employeeId);
    this.dialog.open(TourDialogComponent, { data: tourSteps(user.role), autoFocus: 'dialog', maxWidth: '92vw' });
  }

  /**
   * Opens the tour once per person per browser. "Seen" is remembered in this browser only (a convenience, not a record),
   * so someone signing in from a new device sees it once more, and a blocked or unavailable storage just means it shows each session.
   */
  showOnFirstLogin(): void {
    const user = this.auth.user();
    if (!user || this.hasSeen(user.employeeId)) return;
    this.open();
  }

  private hasSeen(employeeId: number): boolean {
    try { return localStorage.getItem(KEY_PREFIX + employeeId) !== null; } catch { return false; }
  }

  private markSeen(employeeId: number): void {
    try { localStorage.setItem(KEY_PREFIX + employeeId, new Date().toISOString()); } catch { /* storage unavailable: see showOnFirstLogin */ }
  }
}
