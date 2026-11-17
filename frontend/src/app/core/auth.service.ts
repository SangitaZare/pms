import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, finalize, of, shareReplay, tap } from 'rxjs';
import { AuthResponse, ChangePasswordRequest, CurrentUser } from './api.models';

interface Session {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshToken: string;
  user: CurrentUser;
}

const KEY = 'pms.session';

/**
 * Holds the signed-in session. "Remember me" keeps it in localStorage across browser restarts;
 * otherwise it lives in sessionStorage and ends with the tab.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly session = signal<Session | null>(this.read());
  private refreshing$: Observable<AuthResponse> | null = null;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly isLoggedIn = computed(() => this.session() !== null);
  readonly role = computed(() => this.user()?.role ?? null);
  readonly mustChangePassword = computed(() => this.user()?.mustChangePassword ?? false);

  accessToken(): string | null {
    return this.session()?.accessToken ?? null;
  }

  hasRefreshToken(): boolean {
    return !!this.session()?.refreshToken;
  }

  login(email: string, password: string, remember: boolean): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/login', { email: email.trim(), password })
      .pipe(tap(r => this.save(r, remember)));
  }

  changePassword(request: ChangePasswordRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/change-password', request).pipe(tap(r => this.save(r)));
  }

  /** One refresh at a time: requests that fail together wait for the same new token. */
  refresh(): Observable<AuthResponse> {
    if (this.refreshing$) return this.refreshing$;

    const refreshToken = this.session()?.refreshToken ?? '';
    this.refreshing$ = this.http.post<AuthResponse>('/api/auth/refresh', { refreshToken }).pipe(
      tap(r => this.save(r)),
      finalize(() => (this.refreshing$ = null)),
      shareReplay(1));
    return this.refreshing$;
  }

  /** Signs out: tells the server (best effort) and clears the session. */
  logout(): void {
    const refreshToken = this.session()?.refreshToken;
    const request = refreshToken && this.session()
      ? this.http.post('/api/auth/logout', { refreshToken }).pipe(catchError(() => of(null)))
      : of(null);
    request.subscribe(() => this.endSession());
  }

  /** The session can no longer be renewed; go back to the sign-in page. */
  expire(): void {
    this.clear();
    this.router.navigate(['/login'], { queryParams: { expired: 1 } });
  }

  /** The server says a password change is required, whatever this browser last saw. */
  requirePasswordChange(): void {
    const s = this.session();
    if (s && !s.user.mustChangePassword) this.set({ ...s, user: { ...s.user, mustChangePassword: true } });
  }

  /** The signed-in person changed or removed their own picture. */
  setPhotoVersion(version: number | null): void {
    const s = this.session();
    if (s) this.set({ ...s, user: { ...s.user, photoVersion: version } });
  }

  private endSession(): void {
    this.clear();
    this.router.navigate(['/login']);
  }

  private save(response: AuthResponse, remember?: boolean): void {
    const usePersistent = remember ?? this.isPersistent();
    this.clear();
    const session: Session = {
      accessToken: response.accessToken,
      accessTokenExpiresAtUtc: response.accessTokenExpiresAtUtc,
      refreshToken: response.refreshToken,
      user: response.user
    };
    this.write(session, usePersistent);
    this.session.set(session);
  }

  private set(session: Session): void {
    this.write(session, this.isPersistent());
    this.session.set(session);
  }

  private clear(): void {
    this.session.set(null);
    try {
      localStorage.removeItem(KEY);
      sessionStorage.removeItem(KEY);
    } catch { /* storage can be blocked; the in-memory session is already cleared */ }
  }

  private isPersistent(): boolean {
    try { return localStorage.getItem(KEY) !== null; } catch { return false; }
  }

  private write(session: Session, persistent: boolean): void {
    try {
      (persistent ? localStorage : sessionStorage).setItem(KEY, JSON.stringify(session));
    } catch { /* private mode: the session still works until the page closes */ }
  }

  private read(): Session | null {
    try {
      const raw = localStorage.getItem(KEY) ?? sessionStorage.getItem(KEY);
      return raw ? (JSON.parse(raw) as Session) : null;
    } catch {
      return null;
    }
  }
}
