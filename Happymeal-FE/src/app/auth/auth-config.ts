import { InjectionToken } from '@angular/core';

/**
 * Placeholder only. The real OAuth client id is public but environment specific and
 * must never be committed here: replace it at build/deploy time (see README, #35).
 */
export const googleClientIdPlaceholder = 'REPLACE_WITH_GOOGLE_CLIENT_ID.apps.googleusercontent.com';

export const GOOGLE_CLIENT_ID = new InjectionToken<string>('GOOGLE_CLIENT_ID', {
  providedIn: 'root',
  factory: () => googleClientIdPlaceholder,
});
