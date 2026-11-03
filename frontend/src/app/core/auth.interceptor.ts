import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

const isAuthEndpoint = (url: string) => url.includes('/api/auth/login') || url.includes('/api/auth/refresh');

const withToken = (req: HttpRequest<unknown>, token: string | null) =>
  token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

/**
 * Adds the access token to every API call. When the API answers 401 the refresh token is used once to get a new
 * pair and the call is repeated; if that fails too, the user goes back to the sign-in page.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  const skip = isAuthEndpoint(req.url);
  return next(skip ? req : withToken(req, auth.accessToken())).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401 && !skip && auth.hasRefreshToken()) {
        return auth.refresh().pipe(
          switchMap(() => next(withToken(req, auth.accessToken()))),
          catchError(refreshError => {
            auth.expire();
            return throwError(() => refreshError);
          }));
      }

      if (error.status === 403 && error.error?.code === 'password_change_required') {
        auth.requirePasswordChange();
        router.navigate(['/change-password']);
      }
      return throwError(() => error);
    }));
};
