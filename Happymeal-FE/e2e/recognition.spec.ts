import { expect, Page, test } from '@playwright/test';
import { seedSession } from './auth';

const draft = {
  id: 'example',
  name: 'Sopa de casa',
  description: null,
  ingredients: [{ name: 'Sal', quantity: 1, unit: 'g', remark: null }],
  steps: ['Mezclar'],
  tags: [],
  servings: null,
  preparationMinutes: null,
  version: 1,
  isPublished: false,
  isHidden: false,
};

const lines = [
  {
    text: '200 g de harina',
    quantity: 200,
    unit: 'g',
    name: 'harina',
    remark: null,
    mark: null,
  },
  {
    text: '2-3 dientes de ajo',
    quantity: null,
    unit: 'diente',
    name: 'ajo',
    remark: null,
    mark: 'range',
  },
  { text: 'x'.repeat(250), quantity: null, unit: null, name: null, remark: null, mark: 'tooLong' },
  {
    text: 'sal al gusto',
    quantity: null,
    unit: null,
    name: 'sal',
    remark: 'al gusto',
    mark: null,
  },
];

const typed = lines.map((line) => line.text).join('\n');

/** Serves one draft and records what is sent to recognition and what would change the server. */
async function mockApi(page: Page, failures = 0) {
  const recognized: unknown[] = [];
  const writes: { method: string; body: unknown }[] = [];
  let saved: object = draft;
  await page.route('**/api/**', (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname;
    if (path === '/api/recipes/ingredients/recognition') {
      recognized.push(request.postDataJSON());
      return recognized.length <= failures
        ? route.fulfill({ status: 503, json: { code: 'recognition.unavailable' } })
        : route.fulfill({ json: { lines } });
    }
    if (request.method() !== 'GET') {
      const body = request.postDataJSON();
      writes.push({ method: request.method(), body });
      saved = { ...draft, ...body, version: 2 };
      return route.fulfill({ json: saved });
    }
    return route.fulfill({ json: path === '/api/recipes' ? [saved] : saved });
  });
  return { recognized, writes };
}

async function openEditor(page: Page) {
  await page.goto('/recipes/example');
  await page.getByRole('button', { name: 'Editar borrador' }).click();
}

async function recognize(page: Page) {
  await page.getByRole('textbox', { name: 'Texto de ingredientes' }).fill(typed);
  await page.getByRole('button', { name: 'Reconocer ingredientes' }).click();
}

const line = (page: Page, number: number) =>
  page.getByRole('group', { name: `Línea ${number}`, exact: true });

/** The values of the ingredient rows of the recipe form, as the member sees them. */
const formRows = (page: Page) =>
  page
    .locator('[formarrayname="ingredients"] .ingredient-row')
    .evaluateAll((rows) =>
      rows.map((row) =>
        [...row.querySelectorAll<HTMLInputElement | HTMLSelectElement>('input, select')].map(
          (control) => control.value,
        ),
      ),
    );

/** Compared with the configured width: a mobile viewport widens itself to fit what overflows. */
async function expectNoHorizontalOverflow(page: Page) {
  const width = await page.evaluate(() => document.documentElement.scrollWidth);
  expect(width).toBeLessThanOrEqual(page.viewportSize()!.width);
}

test.beforeEach(async ({ page }) => {
  await seedSession(page);
});

test('adds the corrected, kept lines and writes them only on save', async ({ page }, testInfo) => {
  const api = await mockApi(page);
  await openEditor(page);
  await expectNoHorizontalOverflow(page);
  await recognize(page);
  const status = page.locator('.recognition-status');
  await expect(status).toHaveText('4 líneas para revisar. 2 necesitan atención.');
  await expect(page.locator('.original')).toHaveText(lines.map((l) => l.text));
  await expect(line(page, 2)).toContainText('intervalo');
  await expect(line(page, 3)).toContainText('demasiado larga');
  expect(api.recognized).toEqual([{ text: typed }]);
  await expectNoHorizontalOverflow(page);
  await page.screenshot({ path: testInfo.outputPath('review.png'), fullPage: true });

  await line(page, 1).getByRole('spinbutton', { name: 'Cantidad' }).fill('250');
  await line(page, 1).getByRole('combobox', { name: 'Unidad' }).selectOption('kg');
  await line(page, 1).getByRole('textbox', { name: 'Observación' }).fill('integral');
  await line(page, 2).getByRole('textbox', { name: 'Ingrediente' }).fill('ajo morado');
  await page.getByRole('button', { name: 'Descartar línea 3' }).click();
  await expect(status).toHaveText('3 líneas para revisar. 1 necesita atención.');

  // Text the browser cannot read as a number must not be dropped silently.
  const quantity = line(page, 2).getByRole('spinbutton', { name: 'Cantidad' });
  await quantity.pressSequentially('2-3');
  const confirm = page.getByRole('button', { name: 'Añadir 3 ingredientes' });
  await confirm.click();
  await expect(quantity).toHaveAttribute('aria-invalid', 'true');
  await expect(quantity).toBeFocused();
  await expect(page.locator('#recognized-quantity-error-2')).toContainText('Revisa');
  await expect(page.getByRole('alert')).toContainText('estas líneas: 2.');
  expect(await formRows(page)).toEqual([['Sal', '1', 'g', '']]);
  await expectNoHorizontalOverflow(page);
  await quantity.fill('3');
  await confirm.click();

  await expect(status).toContainText('3 ingredientes añadidos');
  await expect(page.locator('.recognized-line')).toHaveCount(0);
  expect(await formRows(page)).toEqual([
    ['Sal', '1', 'g', ''],
    ['harina', '250', 'kg', 'integral'],
    ['ajo morado', '3', 'diente', ''],
    ['sal', '', '', 'al gusto'],
  ]);
  await expectNoHorizontalOverflow(page);
  expect(api.writes).toEqual([]);

  await page.getByRole('button', { name: 'Guardar borrador' }).click();
  await expect(page.locator('.ingredients li')).toHaveCount(4);
  expect(api.writes).toEqual([
    {
      method: 'PUT',
      body: expect.objectContaining({
        ingredients: [
          { name: 'Sal', quantity: 1, unit: 'g', remark: null },
          { name: 'harina', quantity: 250, unit: 'kg', remark: 'integral' },
          { name: 'ajo morado', quantity: 3, unit: 'diente', remark: null },
          { name: 'sal', quantity: null, unit: null, remark: 'al gusto' },
        ],
      }),
    },
  ]);
});

test('adds and writes nothing when the review or the editor is left', async ({ page }) => {
  const api = await mockApi(page);
  await openEditor(page);
  const text = page.getByRole('textbox', { name: 'Texto de ingredientes' });

  await recognize(page);
  await page.locator('.recognition .cancel').click();
  await expect(page.locator('.recognized-line')).toHaveCount(0);
  await expect(text).toHaveValue(typed);
  expect(await formRows(page)).toEqual([['Sal', '1', 'g', '']]);

  // Leaving the editor with a review open.
  await page.getByRole('button', { name: 'Reconocer ingredientes' }).click();
  await expect(page.locator('.recognized-line')).toHaveCount(4);
  await page.locator('.recipe-form > .actions').getByRole('button', { name: 'Cancelar' }).click();
  await expect(page.locator('.ingredients li')).toHaveCount(1);
  await page.getByRole('button', { name: 'Editar borrador' }).click();
  // Polled: the click returns before the editor is drawn again.
  await expect.poll(() => formRows(page)).toEqual([['Sal', '1', 'g', '']]);
  await expect(page.locator('.recognized-line')).toHaveCount(0);

  // Leaving the page with a review open.
  await recognize(page);
  await expect(page.locator('.recognized-line')).toHaveCount(4);
  await page.getByRole('link', { name: 'Volver al recetario' }).click();
  await expect(page.getByRole('heading', { name: 'Sopa de casa' })).toBeVisible();
  await openEditor(page);
  await expect(page.locator('.recognized-line')).toHaveCount(0);
  await expect(text).toHaveValue('');
  expect(await formRows(page)).toEqual([['Sal', '1', 'g', '']]);
  expect(api.writes).toEqual([]);
});

test('keeps the typed text after a failure and recognizes it on retry', async ({ page }) => {
  const api = await mockApi(page, 1);
  await openEditor(page);
  await recognize(page);
  await expect(page.getByRole('alert')).toContainText('No se ha podido reconocer');
  const text = page.getByRole('textbox', { name: 'Texto de ingredientes' });
  await expect(text).toHaveValue(typed);
  await expect(page.locator('.recognized-line')).toHaveCount(0);
  await expectNoHorizontalOverflow(page);

  await page.getByRole('button', { name: 'Reconocer ingredientes' }).click();
  await expect(page.locator('.recognized-line')).toHaveCount(4);
  await expect(page.getByRole('alert')).toHaveCount(0);
  expect(api.recognized).toEqual([{ text: typed }, { text: typed }]);
  expect(await formRows(page)).toEqual([['Sal', '1', 'g', '']]);
  expect(api.writes).toEqual([]);
});
