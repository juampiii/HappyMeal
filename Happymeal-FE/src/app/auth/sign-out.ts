import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { AuthSession } from './auth-session';
import { GoogleIdentity } from './google-identity';
import { signInPath } from './auth-routes';

/**
 * Returns an action that ends the session and shows the sign-in page. The local session is
 * cleared first, so the page never waits for the API to revoke the refresh token.
 * Call it from an injection context (a field initializer).
 */
export function createSignOut(): () => Promise<void> {
  const auth = inject(AuthSession);
  const router = inject(Router);
  const google = inject(GoogleIdentity);
  return async () => {
    void auth.signOut();
    void google.disableAutoSelect();
    await router.navigateByUrl(`/${signInPath}`);
  };
}
