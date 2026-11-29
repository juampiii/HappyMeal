import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthSession } from './auth-session';
import { signInPath } from './auth-routes';

/** Lets signed-in members through and sends unsigned visitors to the sign-in page. */
export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthSession);
  const router = inject(Router);
  return auth.isSignedIn() || router.createUrlTree(['/', signInPath]);
};
