import { Page, Route } from '@playwright/test';

const days = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday'] as const;
const mealTypes = ['lunch', 'dinner'] as const;

interface Planned {
  id: string;
  recipeId: string;
  servings: number;
}
interface Recipe {
  id: string;
  name: string;
  servings: number;
  hidden: boolean;
}

const pad = (value: number) => String(value).padStart(2, '0');
export const isoDate = (date: Date) =>
  `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;

/** The Monday of the week that contains the date, like the application computes it. */
export function mondayOf(date = new Date()) {
  const monday = new Date(date.getFullYear(), date.getMonth(), date.getDate());
  monday.setDate(monday.getDate() - ((monday.getDay() + 6) % 7));
  return isoDate(monday);
}

export function shiftWeek(weekStart: string, weeks: number) {
  const [year, month, day] = weekStart.split('-').map(Number);
  return isoDate(new Date(year, month - 1, day + weeks * 7));
}

export const recipes: Recipe[] = [
  { id: 'r-lentils', name: 'Lentils', servings: 4, hidden: false },
  { id: 'r-rice', name: 'Rice', servings: 2, hidden: false },
  { id: 'r-soup', name: 'Old soup', servings: 2, hidden: true },
];

/**
 * A stateful stand-in for the MenuPlanning API of the contract of story 38: a change is kept and
 * shows after the refetch. Weeks are keyed by Monday; a week before the current one is read only.
 */
export async function mockMenuApi(page: Page, householdSize = 2) {
  const weeks = new Map<string, Map<string, Planned[]>>();
  let counter = 0;
  const calls: string[] = [];
  const meals = (weekStart: string) => {
    if (!weeks.has(weekStart)) weeks.set(weekStart, new Map());
    return weeks.get(weekStart)!;
  };
  const key = (day: string, mealType: string) => `${day}/${mealType}`;
  const planned = (weekStart: string, entry: Planned) => {
    const recipe = recipes.find((r) => r.id === entry.recipeId)!;
    return {
      id: entry.id,
      recipeId: entry.recipeId,
      name: recipe.name,
      servings: entry.servings,
      exceedsHouseholdSize: entry.servings > householdSize,
      recipeHidden: recipe.hidden,
    };
  };
  const view = (weekStart: string) => {
    const [year, month, day] = weekStart.split('-').map(Number);
    return {
      weekStart,
      isPast: weekStart < mondayOf(),
      householdSize,
      days: days.map((name, index) => ({
        day: name,
        date: isoDate(new Date(year, month - 1, day + index)),
        meals: mealTypes.map((mealType) => ({
          mealType,
          plannedRecipes: (meals(weekStart).get(key(name, mealType)) ?? []).map((entry) =>
            planned(weekStart, entry),
          ),
        })),
      })),
    };
  };
  const problem = (route: Route, status: number, code: string) =>
    route.fulfill({
      status,
      contentType: 'application/problem+json',
      json: { status, code, title: 'Server prose', detail: 'Server prose' },
    });

  await page.route(/\/api\/menus(\/|$|\?)/, async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const method = request.method();
    calls.push(`${method} ${url.pathname}`);
    const path = url.pathname.replace(/^\/api\/menus\/?/, '');

    if (method === 'GET' && path === 'recipes') {
      const name = (url.searchParams.get('name') ?? '').toLowerCase();
      const items = recipes
        .filter((r) => !r.hidden && r.name.toLowerCase().includes(name))
        .map(({ id, name: recipeName, servings }) => ({ id, name: recipeName, servings }));
      return route.fulfill({ json: { items } });
    }
    if (method === 'GET' && /^\d{4}-\d{2}-\d{2}$/.test(path)) {
      return route.fulfill({ json: view(path) });
    }

    const match =
      /^(\d{4}-\d{2}-\d{2})\/days\/(\w+)\/meals\/(\w+)\/recipes(?:\/([^/]+)(\/recipe)?)?$/.exec(
        path,
      );
    if (!match) return route.fulfill({ status: 404 });
    const [, weekStart, day, mealType, id, replacing] = match;
    if (
      !(days as readonly string[]).includes(day) ||
      !(mealTypes as readonly string[]).includes(mealType)
    )
      return route.fulfill({ status: 404 });
    if (weekStart < mondayOf()) return problem(route, 409, 'menu.weekReadOnly');
    const list = meals(weekStart);
    const entries = list.get(key(day, mealType)) ?? [];
    const body = request.postDataJSON() ?? {};
    const available = (recipeId: string) => recipes.some((r) => r.id === recipeId && !r.hidden);

    if (method === 'POST' && !id) {
      if (!available(body.recipeId)) return problem(route, 404, 'menu.recipeNotAvailable');
      if (entries.some((e) => e.recipeId === body.recipeId))
        return problem(route, 409, 'menu.recipeAlreadyInMeal');
      const entry = {
        id: `p${++counter}`,
        recipeId: body.recipeId,
        servings: body.servings ?? householdSize,
      };
      list.set(key(day, mealType), [...entries, entry]);
      return route.fulfill({ status: 201, json: planned(weekStart, entry) });
    }
    const entry = entries.find((e) => e.id === id);
    if (!entry) return problem(route, 404, 'menu.plannedRecipeNotFound');
    if (method === 'PUT' && !replacing) {
      entry.servings = body.servings;
      return route.fulfill({ json: planned(weekStart, entry) });
    }
    if (method === 'PUT' && replacing) {
      if (!available(body.recipeId)) return problem(route, 404, 'menu.recipeNotAvailable');
      if (entries.some((e) => e.recipeId === body.recipeId))
        return problem(route, 409, 'menu.recipeAlreadyInMeal');
      entry.recipeId = body.recipeId;
      return route.fulfill({ json: planned(weekStart, entry) });
    }
    if (method === 'DELETE') {
      list.set(
        key(day, mealType),
        entries.filter((e) => e !== entry),
      );
      return route.fulfill({ status: 204 });
    }
    return route.fulfill({ status: 404 });
  });

  return {
    calls,
    /** Plans a recipe directly in the mock, as if it had been added earlier. */
    plan(
      weekStart: string,
      day: string,
      mealType: string,
      recipeId: string,
      servings = householdSize,
    ) {
      const list = meals(weekStart);
      const entries = list.get(key(day, mealType)) ?? [];
      list.set(key(day, mealType), [...entries, { id: `p${++counter}`, recipeId, servings }]);
    },
  };
}
