import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * The second header that carries the bearer token. In AWS, CloudFront signs the request to
 * the API and overwrites Authorization, so the API reads the token from this one there.
 */
export const SETTLEDESK_AUTHORIZATION = 'X-SettleDesk-Authorization';

/** Adds the bearer token to API calls and returns to the login page when the API rejects it. */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const token = auth.token();
  const isLogin = request.url.endsWith('/api/auth/login');

  const outgoing =
    token && !isLogin
      ? request.clone({ setHeaders: { Authorization: `Bearer ${token}`, [SETTLEDESK_AUTHORIZATION]: `Bearer ${token}` } })
      : request;

  return next(outgoing).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401 && !isLogin) {
        auth.logout();
        void router.navigate(['/login']);
      }
      return throwError(() => error);
    }),
  );
};
