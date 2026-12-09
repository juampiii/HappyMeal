import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Menus, mondayOf } from './menu';

describe('Menus service', () => {
  let http: HttpTestingController;
  let menus: Menus;
  const base = '/api/menus/2026-12-07/days/monday/meals/lunch/recipes';
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    menus = TestBed.inject(Menus);
  });
  afterEach(() => http.verify());

  it('reads a week by its Monday', async () => {
    const result = menus.week('2026-12-07');
    http
      .expectOne({ method: 'GET', url: '/api/menus/2026-12-07' })
      .flush({ weekStart: '2026-12-07' });
    expect((await result).weekStart).toBe('2026-12-07');
  });

  it('lists recipes with an optional trimmed name filter', async () => {
    const all = menus.recipes();
    http.expectOne('/api/menus/recipes').flush({ items: [] });
    await all;
    const some = menus.recipes(' len ');
    const request = http.expectOne((r) => r.url === '/api/menus/recipes');
    expect(request.request.params.get('name')).toBe('len');
    request.flush({ items: [{ id: 'r', name: 'Lentils', servings: 2 }] });
    expect((await some).items[0].name).toBe('Lentils');
  });

  it('adds with or without servings', async () => {
    const withServings = menus.add('2026-12-07', 'monday', 'lunch', 'r1', 3);
    const first = http.expectOne({ method: 'POST', url: base });
    expect(first.request.body).toEqual({ recipeId: 'r1', servings: 3 });
    first.flush({});
    await withServings;
    const without = menus.add('2026-12-07', 'monday', 'lunch', 'r1');
    const second = http.expectOne({ method: 'POST', url: base });
    expect(second.request.body).toEqual({ recipeId: 'r1' });
    second.flush({});
    await without;
  });

  it('changes servings, replaces and removes a planned recipe', async () => {
    const change = menus.changeServings('2026-12-07', 'monday', 'lunch', 'p1', 4);
    const put = http.expectOne({ method: 'PUT', url: `${base}/p1` });
    expect(put.request.body).toEqual({ servings: 4 });
    put.flush({});
    await change;
    const replace = menus.replace('2026-12-07', 'monday', 'lunch', 'p1', 'r2');
    const swap = http.expectOne({ method: 'PUT', url: `${base}/p1/recipe` });
    expect(swap.request.body).toEqual({ recipeId: 'r2' });
    swap.flush({});
    await replace;
    const remove = menus.remove('2026-12-07', 'monday', 'lunch', 'p1');
    http
      .expectOne({ method: 'DELETE', url: `${base}/p1` })
      .flush(null, { status: 204, statusText: 'No Content' });
    await remove;
  });

  it('finds the Monday of any day of the week as yyyy-MM-dd', () => {
    expect(mondayOf(new Date(2026, 11, 13))).toBe('2026-12-07');
    expect(mondayOf(new Date(2026, 11, 7))).toBe('2026-12-07');
    expect(mondayOf(new Date(2027, 0, 1))).toBe('2026-12-28');
  });
});
