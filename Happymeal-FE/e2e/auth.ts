import { Page } from '@playwright/test';

export const googleCredential = 'e2e-google-credential';
export const googleButtonName = 'Google test sign-in';

/** A session as the API returns it. The access token never expires during a test. */
export const memberSession = {
  accessToken: 'access-e2e',
  accessTokenExpiresAt: '2099-01-01T00:15:00Z',
  refreshToken: 'refresh-e2e',
  refreshTokenExpiresAt: '2099-04-01T00:00:00Z',
  member: { email: 'ana@example.com', displayName: 'Ana' },
};

/** Starts the page already signed in. The seed runs once per tab, so a later sign-out sticks. */
export async function seedSession(page: Page) {
  await page.addInitScript((session) => {
    if (window.sessionStorage.getItem('e2e-session-seeded')) return;
    window.sessionStorage.setItem('e2e-session-seeded', '1');
    window.localStorage.setItem('happymeal.session', JSON.stringify(session));
  }, memberSession);
}

/** Replaces Google Identity Services with a stub: no request ever reaches Google. */
export async function stubGoogle(page: Page) {
  // The tracked client id is empty, which the app reports as "not configured".
  await page.addInitScript(() => {
    (window as unknown as Record<string, string>)['__HAPPYMEAL_GOOGLE_CLIENT_ID__'] =
      'e2e-client.apps.googleusercontent.com';
  });
  await page.route('https://accounts.google.com/gsi/client', (route) =>
    route.fulfill({
      contentType: 'text/javascript',
      body: `
        window.google = { accounts: { id: {
          initialize(config) { window.__googleCallback = config.callback; },
          renderButton(parent) {
            const button = document.createElement('button');
            button.type = 'button';
            button.textContent = ${JSON.stringify(googleButtonName)};
            button.addEventListener('click', () =>
              window.__googleCallback({ credential: ${JSON.stringify(googleCredential)} }));
            parent.replaceChildren(button);
          },
          prompt() {},
          disableAutoSelect() {},
        } } };
      `,
    }),
  );
}
