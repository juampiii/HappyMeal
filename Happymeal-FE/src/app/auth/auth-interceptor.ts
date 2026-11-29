import { inject } from '@angular/core';
import { HttpErrorResponse, HttpEvent, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { Router } from '@angular/router';
import { Observable, catchError, defer, of, switchMap, throwError } from 'rxjs';
import { AuthSession } from './auth-session';
import { noAccessPath, signInPath } from './auth-routes';

/** The session is renewed when the access token expires within this time. */
export const renewalMarginMs = 60_000;

const protectedApi = /^\/api\/(?!auth(\/|$))/;

function withToken(request: HttpRequest<unknown>, token: string | null) {
  return token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;
}

function isNotMember(error: HttpErrorResponse): boolean {
  const body: unknown = error.error;
  return (
    error.status === 403 &&
    body !== null &&
    typeof body === 'object' &&
    (body as { code?: unknown }).code === 'auth.notMember'
  );
}

/**
 * Attaches the bearer token to protected `/api/` calls (never to `/api/auth/*`), renews the
 * session shortly before the token expires, retries once after a 401, and routes a session
 * that ended to sign-in and a non-member to the no-access page.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!protectedApi.test(request.url)) return next(request);
  const auth = inject(AuthSession);
  const router = inject(Router);

  const goTo = (path: string) => {
    void router.navigateByUrl(`/${path}`).catch(() => undefined);
  };

  /** Renews the session. A failed attempt is not thrown: callers check the resulting token. */
  const renew = async () => {
    try {
      await auth.refresh();
    } catch {
      // Ended sessions are cleared by AuthSession; other failures keep it for a later attempt.
    }
  };

  const send = (token: string | null, canRetry: boolean): Observable<HttpEvent<unknown>> =>
    next(withToken(request, token)).pipe(
      catchError((error: unknown) => {
        if (!(error instanceof HttpErrorResponse)) return throwError(() => error);
        if (isNotMember(error)) {
          // A removed member must not keep a local session.
          auth.clear();
          goTo(noAccessPath);
        } else if (error.status === 401 && canRetry) {
          // Another call may already have renewed the session: then just retry with that token.
          const current = auth.accessToken();
          const renewal: Observable<void> =
            current !== null && current !== token ? of(undefined) : defer(renew);
          return renewal.pipe(
            switchMap(() => {
              const renewed = auth.accessToken();
              if (renewed === null) {
                goTo(signInPath);
                return throwError(() => error);
              }
              // An unchanged token means the renewal failed for a reason that kept the session.
              return renewed === token ? throwError(() => error) : send(renewed, false);
            }),
          );
        }
        return throwError(() => error);
      }),
    );

  const hadSession = auth.isSignedIn();
  return defer(async () => {
    const expiresAt = auth.accessTokenExpiresAt();
    if (expiresAt && expiresAt.getTime() - Date.now() <= renewalMarginMs) await renew();
  }).pipe(
    switchMap(() => {
      const token = auth.accessToken();
      if (token === null && hadSession) {
        // The proactive renewal ended the session: do not send the call.
        goTo(signInPath);
        const status = 401;
        return throwError(
          () => new HttpErrorResponse({ url: request.url, status, statusText: 'Unauthorized' }),
        );
      }
      return send(token, true);
    }),
  );
};
