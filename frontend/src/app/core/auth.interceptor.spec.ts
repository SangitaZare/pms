import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthResponse } from './api.models';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

/** The test environment has no browser storage, so a small in-memory one stands in for it. */
class MemoryStorage {
  private data = new Map<string, string>();
  getItem(key: string) { return this.data.get(key) ?? null; }
  setItem(key: string, value: string) { this.data.set(key, String(value)); }
  removeItem(key: string) { this.data.delete(key); }
  clear() { this.data.clear(); }
}
const useMemoryStorage = () => {
  vi.stubGlobal("localStorage", new MemoryStorage());
  vi.stubGlobal("sessionStorage", new MemoryStorage());
};

const user = {
  employeeId: 1, employeeCode: 'EMP0014', email: 'rahul@company.com', firstName: 'Rahul', lastName: 'Patil', fullName: 'Rahul Patil',
  role: 'Employee' as const, department: 'Engineering', designation: 'Engineer', mustChangePassword: false,
  mobile: '9876543210', dateOfBirth: '1997-02-04', dateOfJoining: '2023-06-12'
};
const tokens = (n: number): AuthResponse => ({
  accessToken: `access-${n}`, accessTokenExpiresAtUtc: '2026-11-03T05:00:00Z', refreshToken: `refresh-${n}`, refreshTokenExpiresAtUtc: '2026-11-10T05:00:00Z', user
});

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;
  const navigate = vi.fn();

  beforeEach(() => {
    useMemoryStorage();
    navigate.mockReset();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: Router, useValue: { navigate, navigateByUrl: navigate } }
      ]
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  const signIn = () => {
    auth.login('rahul@company.com', 'x', true).subscribe();
    backend.expectOne('/api/auth/login').flush(tokens(1));
  };

  it('sends the access token with every API call', () => {
    signIn();
    http.get('/api/employees').subscribe();
    const req = backend.expectOne('/api/employees');
    expect(req.request.headers.get('Authorization')).toBe('Bearer access-1');
    req.flush([]);
  });

  it('does not attach a token to login itself', () => {
    signIn();
    auth.login('a@b.co', 'x', false).subscribe();
    const req = backend.expectOne('/api/auth/login');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush(tokens(1));
  });

  it('refreshes once on a 401 and repeats the call with the new token', () => {
    signIn();
    let result: unknown;
    http.get('/api/leaves/my').subscribe(r => (result = r));

    backend.expectOne('/api/leaves/my').flush({}, { status: 401, statusText: 'Unauthorized' });
    const refresh = backend.expectOne('/api/auth/refresh');
    expect(refresh.request.body).toEqual({ refreshToken: 'refresh-1' });
    refresh.flush(tokens(2));

    const retry = backend.expectOne('/api/leaves/my');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer access-2');
    retry.flush([{ id: 1 }]);
    expect(result).toEqual([{ id: 1 }]);
  });

  it('shares one refresh between calls that fail together', () => {
    signIn();
    http.get('/api/a').subscribe();
    http.get('/api/b').subscribe();
    backend.expectOne('/api/a').flush({}, { status: 401, statusText: 'x' });
    backend.expectOne('/api/b').flush({}, { status: 401, statusText: 'x' });

    backend.expectOne('/api/auth/refresh').flush(tokens(2));   // exactly one refresh request
    backend.expectOne('/api/a').flush([]);
    backend.expectOne('/api/b').flush([]);
  });

  it('signs the user out when the refresh itself fails', () => {
    signIn();
    let failed = false;
    http.get('/api/leaves/my').subscribe({ error: () => (failed = true) });

    backend.expectOne('/api/leaves/my').flush({}, { status: 401, statusText: 'x' });
    backend.expectOne('/api/auth/refresh').flush({}, { status: 401, statusText: 'x' });

    expect(failed).toBe(true);
    expect(auth.isLoggedIn()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { expired: 1 } });
  });

  it('does not try to refresh a failed login', () => {
    http.post('/api/auth/login', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/auth/login').flush({}, { status: 401, statusText: 'x' });
    backend.expectNone('/api/auth/refresh');
  });

  it('sends the user to change their temporary password when the server says so', () => {
    signIn();
    http.get('/api/employees').subscribe({ error: () => undefined });
    backend.expectOne('/api/employees').flush({ code: 'password_change_required' }, { status: 403, statusText: 'Forbidden' });

    expect(auth.mustChangePassword()).toBe(true);
    expect(navigate).toHaveBeenCalledWith(['/change-password']);
  });

  it('leaves other 403s alone', () => {
    signIn();
    http.get('/api/employees').subscribe({ error: () => undefined });
    backend.expectOne('/api/employees').flush({}, { status: 403, statusText: 'Forbidden' });
    expect(navigate).not.toHaveBeenCalled();
  });
});

describe('AuthService session storage', () => {
  beforeEach(() => {
    useMemoryStorage();
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), { provide: Router, useValue: { navigate: vi.fn() } }] });
  });

  it('remember me keeps the session across browser restarts; otherwise it ends with the tab', () => {
    const backend = TestBed.inject(HttpTestingController);
    const auth = TestBed.inject(AuthService);

    auth.login('a@b.co', 'x', true).subscribe();
    backend.expectOne('/api/auth/login').flush(tokens(1));
    expect(localStorage.getItem('pms.session')).not.toBeNull();
    expect(sessionStorage.getItem('pms.session')).toBeNull();

    auth.login('a@b.co', 'x', false).subscribe();
    backend.expectOne('/api/auth/login').flush(tokens(2));
    expect(localStorage.getItem('pms.session')).toBeNull();
    expect(sessionStorage.getItem('pms.session')).not.toBeNull();
  });
});
