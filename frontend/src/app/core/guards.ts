import { inject } from '@angular/core';
import { CanActivateFn, CanMatchFn, Router } from '@angular/router';
import { Role } from './api.models';
import { AuthService } from './auth.service';

/** Signed in, and (until the temporary password is replaced) nowhere but the change-password page. */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isLoggedIn()) {
    return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  }
  if (auth.mustChangePassword()) {
    return router.createUrlTree(['/change-password']);
  }
  return true;
};

/** The change-password page itself: only needs a signed-in user. */
export const signedInGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isLoggedIn() ? true : inject(Router).createUrlTree(['/login']);
};

/** Pages for people who are not signed in yet. */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  if (!auth.isLoggedIn()) return true;
  return inject(Router).createUrlTree([auth.mustChangePassword() ? '/change-password' : '/dashboard']);
};

/** Lets two routes share one URL: the first whose roles match the signed-in person wins (e.g. each role's own dashboard). */
export const roleMatch = (...allowed: Role[]): CanMatchFn => () => {
  const role = inject(AuthService).role();
  return !!role && allowed.includes(role);
};

/** Screens the server also protects; this keeps the wrong role from seeing a page that would only show errors. */
export const roleGuard = (...allowed: Role[]): CanActivateFn => () => {
  const role = inject(AuthService).role();
  return role && allowed.includes(role) ? true : inject(Router).createUrlTree(['/dashboard']);
};
