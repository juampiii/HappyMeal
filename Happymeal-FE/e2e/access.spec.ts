import { expect, test } from '@playwright/test';
import { googleButtonName, googleCredential, memberSession, seedSession, stubGoogle } from './auth';

const recipe = {
  id: 'sopa',
  name: 'Sopa de casa',
  description: null,
  ingredients: [{ name: 'Sal', quantity: 1, unit: 'g' }],
  steps: ['Mezclar'],
  tags: [],
  servings: null,
  preparationMinutes: null,
  version: 1,
  isPublished: true,
  isHidden: false,
};

test('a member signs in with Google and sees the recipes', async ({ page }) => {
  await stubGoogle(page);
  let exchanged: unknown = null;
  let authorization: string | null = null;
  await page.route('**/api/auth/google', (route) => {
    exchanged = route.request().postDataJSON();
    return route.fulfill({ json: memberSession });
  });
  await page.route('**/api/recipes', (route) => {
    authorization = route.request().headers()['authorization'] ?? null;
    return route.fulfill({ json: [recipe] });
  });
  await page.goto('/');
  await expect(page).toHaveURL(/\/sign-in$/);
  await expect(page.getByRole('heading', { name: 'Entra en nuestro recetario' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Cerrar sesión' })).toHaveCount(0);
  await page.getByRole('button', { name: googleButtonName }).click();
  await expect(page.getByRole('heading', { name: 'Sopa de casa' })).toBeVisible();
  await expect(page).not.toHaveURL(/sign-in/);
  expect(exchanged).toEqual({ idToken: googleCredential });
  expect(authorization).toBe('Bearer access-e2e');
  await expect(page.getByRole('button', { name: 'Cerrar sesión' })).toBeVisible();
});

test('a rejected Google token shows a translated error and stays on sign-in', async ({ page }) => {
  await stubGoogle(page);
  await page.route('**/api/auth/google', (route) =>
    route.fulfill({ status: 401, json: { code: 'auth.invalidGoogleToken' } }),
  );
  await page.goto('/sign-in');
  await page.getByRole('button', { name: googleButtonName }).click();
  await expect(page.getByRole('alert')).toContainText('No hemos podido verificar tu cuenta');
  await page.getByRole('combobox', { name: 'Idioma' }).selectOption('en');
  await expect(page.getByRole('alert')).toContainText('We could not verify your Google account');
  await expect(page).toHaveURL(/\/sign-in$/);
});

test('a non-member sees the no-access notice and no recipe data', async ({ page }) => {
  await stubGoogle(page);
  let recipeRequests = 0;
  await page.route('**/api/auth/google', (route) =>
    route.fulfill({ status: 403, json: { code: 'auth.notMember' } }),
  );
  await page.route('**/api/recipes', (route) => {
    recipeRequests++;
    return route.fulfill({ json: [recipe] });
  });
  await page.goto('/sign-in');
  await page.getByRole('button', { name: googleButtonName }).click();
  await expect(page).toHaveURL(/\/no-access$/);
  await expect(
    page.getByRole('heading', { name: 'No tienes acceso a este recetario' }),
  ).toBeVisible();
  await expect(page.locator('body')).not.toContainText('Sopa de casa');
  await expect(page.getByRole('button', { name: 'Cerrar sesión' })).toHaveCount(0);
  expect(recipeRequests).toBe(0);
  await page.getByRole('button', { name: 'Usar otra cuenta de Google' }).click();
  await expect(page).toHaveURL(/\/sign-in$/);
  await expect(page.getByRole('button', { name: googleButtonName })).toBeVisible();
});

test('a session whose member was removed ends on the no-access notice', async ({ page }) => {
  await seedSession(page);
  await page.route('**/api/recipes', (route) =>
    route.fulfill({ status: 403, json: { code: 'auth.notMember' } }),
  );
  await page.goto('/');
  await expect(page).toHaveURL(/\/no-access$/);
  await expect(page.locator('body')).not.toContainText('Sopa de casa');
  expect(await page.evaluate(() => localStorage.getItem('happymeal.session'))).toBeNull();
});

test('an unsigned visitor is sent to sign-in without any recipe request', async ({ page }) => {
  await stubGoogle(page);
  let recipeRequests = 0;
  await page.route('**/api/recipes**', (route) => {
    recipeRequests++;
    return route.fulfill({ json: [recipe] });
  });
  await page.goto('/recipes/new');
  await expect(page).toHaveURL(/\/sign-in$/);
  await expect(page.getByRole('heading', { name: 'Entra en nuestro recetario' })).toBeVisible();
  expect(recipeRequests).toBe(0);
});

test('signing out requires signing in again', async ({ page }) => {
  await stubGoogle(page);
  await seedSession(page);
  let recipeRequests = 0;
  let revoked: unknown = null;
  await page.route('**/api/recipes', (route) => {
    recipeRequests++;
    return route.fulfill({ json: [recipe] });
  });
  await page.route('**/api/auth/sign-out', (route) => {
    revoked = route.request().postDataJSON();
    return route.fulfill({ status: 204 });
  });
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Sopa de casa' })).toBeVisible();
  await page.getByRole('button', { name: 'Cerrar sesión' }).click();
  await expect(page).toHaveURL(/\/sign-in$/);
  await expect(page.getByRole('button', { name: 'Cerrar sesión' })).toHaveCount(0);
  expect(revoked).toEqual({ refreshToken: 'refresh-e2e' });
  await page.goto('/');
  await expect(page).toHaveURL(/\/sign-in$/);
  expect(recipeRequests).toBe(1);
});

test('offers a retry when the Google script cannot be loaded', async ({ page }) => {
  await stubGoogle(page);
  let attempts = 0;
  // Registered last, so it runs first: the first load fails, later ones reach the stub.
  await page.route('https://accounts.google.com/gsi/client', (route) => {
    attempts++;
    return attempts === 1 ? route.abort('failed') : route.fallback();
  });
  await page.goto('/sign-in');
  await expect(page.getByRole('alert')).toContainText(
    'No se ha podido cargar el acceso con Google',
  );
  await page.getByRole('button', { name: 'Reintentar' }).click();
  await expect(page.getByRole('button', { name: googleButtonName })).toBeVisible();
  await expect(page.getByRole('alert')).toHaveCount(0);
});

test('the sign-in page and the header with sign-out do not overflow horizontally', async ({
  page,
}) => {
  const fits = () => page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth);
  await stubGoogle(page);
  await page.goto('/sign-in');
  await expect(page.getByRole('button', { name: googleButtonName })).toBeVisible();
  expect(await fits()).toBe(true);
  await seedSession(page);
  await page.route('**/api/recipes', (route) => route.fulfill({ json: [] }));
  await page.goto('/');
  await expect(page.getByRole('button', { name: 'Cerrar sesión' })).toBeVisible();
  expect(await fits()).toBe(true);
});
