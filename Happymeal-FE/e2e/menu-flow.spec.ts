import { Page, expect, test } from '@playwright/test';
import { seedSession } from './auth';
import { mockMenuApi, mondayOf, shiftWeek } from './menu-api';

const meal = (page: Page, day: string, mealType: 'Comida' | 'Cena') =>
  page
    .locator('section.menu-day')
    .filter({ has: page.getByRole('heading', { name: new RegExp(`^${day}`) }) })
    .locator('app-menu-meal')
    .filter({ has: page.getByRole('heading', { name: mealType }) });

const noPageOverflow = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth);

test('plan the week: add, servings, replace, hidden warning, error, remove and a past week', async ({
  page,
}) => {
  await seedSession(page);
  const api = await mockMenuApi(page, 2);
  const current = mondayOf();
  api.plan(current, 'tuesday', 'lunch', 'r-soup');

  await page.goto('/menu');
  for (const day of ['Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes']) {
    await expect(page.getByRole('heading', { name: new RegExp(`^${day}`) })).toBeVisible();
  }
  await expect(page.getByRole('heading', { name: /^(Sábado|Domingo)/ })).toHaveCount(0);
  const lunch = meal(page, 'Lunes', 'Comida');
  await expect(lunch.getByText('Nada planificado')).toBeVisible();

  // Add through the picker: servings default to the household size.
  await page.getByRole('button', { name: 'Añadir receta a Comida, Lunes' }).click();
  const picker = lunch.getByRole('region', { name: 'Elige una receta' });
  await expect(picker.getByText('Lentils')).toBeVisible();
  await expect(picker.getByText('Old soup')).toHaveCount(0);
  await picker.getByRole('button', { name: 'Elegir Lentils' }).click();
  await expect(lunch.getByText('Receta añadida.')).toBeVisible();
  await expect(lunch.locator('.planned-recipe .planned-name')).toHaveText('Lentils');
  await expect(lunch.getByText('2 raciones')).toBeVisible();
  await expect(lunch.locator('.exceeds-warning')).toHaveCount(0);

  // Servings above the household size: warned, saved anyway.
  await lunch.getByRole('button', { name: 'Cambiar raciones de Lentils' }).click();
  await lunch.getByRole('spinbutton', { name: 'Raciones' }).fill('5');
  await lunch.getByRole('button', { name: 'Guardar raciones' }).click();
  await expect(lunch.getByText('5 raciones')).toBeVisible();
  await expect(lunch.locator('.exceeds-warning')).toHaveText(
    'Son más raciones que personas en el hogar (2).',
  );

  // Replace keeps the servings.
  await lunch.getByRole('button', { name: 'Reemplazar Lentils' }).click();
  await lunch.getByRole('button', { name: 'Elegir Rice' }).click();
  await expect(lunch.getByText('Receta reemplazada.')).toBeVisible();
  await expect(lunch.locator('.planned-recipe .planned-name')).toHaveText('Rice');
  await expect(lunch.getByText('5 raciones')).toBeVisible();

  // Translated error: the recipe is already in the meal; nothing changes.
  await page.getByRole('button', { name: 'Añadir receta a Comida, Lunes' }).click();
  await lunch.getByRole('button', { name: 'Elegir Rice' }).click();
  await expect(lunch.getByRole('alert')).toHaveText('Esa receta ya está en esta comida.');
  await expect(lunch.locator('.planned-recipe .planned-name')).toHaveCount(1);
  await lunch.getByRole('button', { name: 'Cancelar' }).click();

  // A planned recipe that was hidden afterwards.
  const tuesday = meal(page, 'Martes', 'Comida');
  await expect(tuesday.locator('.hidden-warning')).toContainText('Esta receta está oculta.');
  await expect(tuesday.getByRole('link', { name: 'Leer la receta' })).toHaveAttribute(
    'href',
    '/recipes/r-soup',
  );

  expect(await noPageOverflow(page)).toBe(true);

  // Remove, after confirming.
  await lunch.getByRole('button', { name: 'Quitar Rice' }).click();
  await lunch.getByRole('button', { name: 'Sí, quitar' }).click();
  await expect(lunch.getByText('Receta quitada.')).toBeVisible();
  await expect(lunch.getByText('Nada planificado')).toBeVisible();

  // The week was changed in the mock, not only in the view.
  await page.reload();
  await expect(meal(page, 'Martes', 'Comida').locator('.planned-recipe .planned-name')).toHaveText(
    'Old soup',
  );
  await expect(meal(page, 'Lunes', 'Comida').getByText('Nada planificado')).toBeVisible();

  // A past week has a plan but no editing controls.
  const past = shiftWeek(current, -1);
  api.plan(past, 'monday', 'lunch', 'r-lentils');
  await page.getByRole('button', { name: 'Semana anterior' }).click();
  await expect(page).toHaveURL(new RegExp(`week=${past}`));
  await expect(page.getByText('Semana pasada, solo lectura')).toBeVisible();
  await expect(meal(page, 'Lunes', 'Comida').locator('.planned-recipe .planned-name')).toHaveText(
    'Lentils',
  );
  await expect(page.getByRole('button', { name: /Añadir|Cambiar|Reemplazar|Quitar/ })).toHaveCount(
    0,
  );
  expect(await noPageOverflow(page)).toBe(true);
});

test('the day view opens from the weekly view and moves between days', async ({ page }) => {
  await seedSession(page);
  const api = await mockMenuApi(page, 2);
  api.plan(mondayOf(), 'tuesday', 'dinner', 'r-rice', 3);

  await page.goto('/menu');
  await page
    .locator('section.menu-day')
    .filter({ has: page.getByRole('heading', { name: /^Martes/ }) })
    .getByRole('link', { name: 'Ver el día' })
    .click();
  await expect(page).toHaveURL(/\/menu\/day\/tuesday$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Martes' })).toBeVisible();
  await expect(page.getByText('3 raciones')).toBeVisible();
  expect(await noPageOverflow(page)).toBe(true);

  await page.getByRole('link', { name: 'Día siguiente' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Miércoles' })).toBeVisible();
  await page.getByRole('link', { name: 'Volver a la semana' }).click();
  await expect(page).toHaveURL(/\/menu$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Menú semanal' })).toBeVisible();
});
