import { InjectionToken } from '@angular/core';

/**
 * The Google OAuth client id of this deployment. It is a public identifier, not a secret,
 * so it lives here as the one tracked place to configure it (see README, #35). Leave it
 * empty until the id exists: the sign-in page then says that sign-in is not configured.
 */
export const googleClientId = '';

/** Value that documents where the id goes; it is treated like an empty id. */
export const googleClientIdPlaceholder = 'REPLACE_WITH_GOOGLE_CLIENT_ID.apps.googleusercontent.com';

/** Browser tests (Playwright) set this window property before the app starts. */
export const googleClientIdOverrideKey = '__HAPPYMEAL_GOOGLE_CLIENT_ID__';

/** Unit tests override this token; by default it takes the value of `googleClientId`. */
export const GOOGLE_CLIENT_ID = new InjectionToken<string>('GOOGLE_CLIENT_ID', {
  providedIn: 'root',
  factory: () => {
    const override = (globalThis as Record<string, unknown>)[googleClientIdOverrideKey];
    return typeof override === 'string' ? override : googleClientId;
  },
});

export function isGoogleClientIdConfigured(clientId: string): boolean {
  const value = clientId.trim();
  return value !== '' && value !== googleClientIdPlaceholder;
}
