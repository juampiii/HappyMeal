import { expect, test } from '@playwright/test';
import { seedSession } from './auth';

test.use({ viewport: { width: 375, height: 700 } });

const days = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday'];
const week = (weekStart: string, isPast: boolean) => ({
  weekStart,
  isPast,
  householdSize: 2,
  days: days.map((day, index) => ({
    day,
    date: `${weekStart.slice(0, 8)}${String(Number(weekStart.slice(8)) + index).padStart(2, '0')}`,
    meals: ['lunch', 'dinner'].map((mealType) => ({
      mealType,
      plannedRecipes:
        index === 0
          ? [
              {
                id: `${mealType}-1`,
                recipeId: 'r1',
                name: 'Lentejas estofadas con verduras de temporada y un nombre muy largo',
                servings: 2,
                exceedsHouseholdSize: false,
                recipeHidden: false,
              },
            ]
          : [],
    })),
  })),
});

test('the weekly menu fits a 375px phone and past weeks are read only', async ({ page }) => {
  await seedSession(page);
  await page.route(/\/api\/menus\/\d{4}-\d{2}-\d{2}$/, (route) => {
    const weekStart = route.request().url().split('/').pop()!;
    return route.fulfill({ json: week(weekStart, false) });
  });
  await page.route('**/api/menus/2020-01-06', (route) =>
    route.fulfill({ json: week('2020-01-06', true) }),
  );
  await page.goto('/menu');
  await expect(page.getByRole('heading', { name: 'Lunes' })).toBeVisible();
  await expect(page.getByText('2 raciones').first()).toBeVisible();
  const overflows = () =>
    page.evaluate(
      () => document.documentElement.scrollWidth > document.documentElement.clientWidth,
    );
  expect(await overflows()).toBe(false);
  await page.goto('/menu?week=2020-01-06');
  await expect(page.getByText('Semana pasada, solo lectura')).toBeVisible();
  expect(await overflows()).toBe(false);
  await page.screenshot({ path: 'test-results/menu-375.png', fullPage: true });
});
