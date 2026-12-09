import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { MenuMeal } from './menu-meal';
import { Menus, PlannedMeal } from './menu';

const planned = (over: Partial<PlannedMeal['plannedRecipes'][0]> = {}) => ({
  id: 'p1',
  recipeId: 'r1',
  name: 'Lentejas',
  servings: 2,
  exceedsHouseholdSize: false,
  recipeHidden: false,
  ...over,
});

describe('MenuMeal editing', () => {
  beforeEach(() => localStorage.clear());

  async function create(
    api: Record<string, ReturnType<typeof vi.fn>>,
    meal: PlannedMeal,
    isPast = false,
  ) {
    await TestBed.configureTestingModule({
      imports: [MenuMeal],
      providers: [provideRouter([]), { provide: Menus, useValue: api }],
    }).compileComponents();
    const fixture = TestBed.createComponent(MenuMeal);
    fixture.componentRef.setInput('meal', meal);
    fixture.componentRef.setInput('isPast', isPast);
    fixture.componentRef.setInput('weekStart', '2026-12-07');
    fixture.componentRef.setInput('day', 'monday');
    fixture.componentRef.setInput('householdSize', 2);
    const changed = vi.fn();
    fixture.componentInstance.changed.subscribe(changed);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const settle = async () => {
      await fixture.whenStable();
      fixture.detectChanges();
    };
    const click = async (selector: string, index = 0) => {
      el.querySelectorAll<HTMLElement>(selector)[index].click();
      await settle();
    };
    const type = async (selector: string, value: string) => {
      const input = el.querySelector<HTMLInputElement>(selector)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
      await settle();
    };
    return { fixture, el, changed, settle, click, type };
  }

  const lunch = (...recipes: PlannedMeal['plannedRecipes']): PlannedMeal => ({
    mealType: 'lunch',
    plannedRecipes: recipes,
  });

  it('has no editing controls in a past week', async () => {
    const { el } = await create({}, lunch(planned()), true);
    expect(el.querySelectorAll('button').length).toBe(0);
  });

  it('adds a recipe with the default servings and reloads', async () => {
    const api = {
      recipes: vi.fn().mockResolvedValue({ items: [{ id: 'r9', name: 'Paella', servings: 4 }] }),
      add: vi.fn().mockResolvedValue(planned()),
    };
    const { el, click, changed } = await create(api, lunch());
    await click('.add-recipe');
    expect(api.recipes).toHaveBeenCalledWith('');
    expect(el.textContent).toContain('Paella');
    await click('.picker-results button');
    expect(api.add).toHaveBeenCalledWith('2026-12-07', 'monday', 'lunch', 'r9', undefined);
    expect(changed).toHaveBeenCalled();
    expect(el.querySelector('[role="status"]')?.textContent).toContain('añadida');
  });

  it('adds with typed servings and searches by name', async () => {
    const api = {
      recipes: vi.fn().mockResolvedValue({ items: [{ id: 'r9', name: 'Paella', servings: 4 }] }),
      add: vi.fn().mockResolvedValue(planned()),
    };
    const { click, type } = await create(api, lunch());
    await click('.add-recipe');
    await type('input[type="search"]', 'pae');
    await click('form[role="search"] button');
    expect(api.recipes).toHaveBeenLastCalledWith('pae');
    await type('input[type="number"]', '5');
    await click('.picker-results button');
    expect(api.add).toHaveBeenCalledWith('2026-12-07', 'monday', 'lunch', 'r9', 5);
  });

  it('refuses servings below one and keeps the input', async () => {
    const api = {
      recipes: vi.fn().mockResolvedValue({ items: [{ id: 'r9', name: 'Paella', servings: 4 }] }),
      changeServings: vi.fn(),
    };
    const { el, click, type, fixture } = await create(api, lunch(planned()));
    await click('.planned-actions button', 0);
    await type('input[type="number"]', '0');
    await click('form button[type="submit"]');
    expect(api.changeServings).not.toHaveBeenCalled();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('número entero de 1');
    expect(el.querySelector<HTMLInputElement>('input[type="number"]')!.value).toBe('0');
    fixture.componentInstance.i18n.setLanguage('en');
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('whole number');
  });

  it('changes servings and keeps the input when the call fails', async () => {
    const api = {
      changeServings: vi
        .fn()
        .mockRejectedValueOnce(new HttpErrorResponse({ status: 0 }))
        .mockResolvedValue(planned({ servings: 3 })),
    };
    const { el, click, type, changed } = await create(api, lunch(planned()));
    await click('.planned-actions button', 0);
    await type('input[type="number"]', '3');
    await click('form button[type="submit"]');
    expect(el.querySelector('[role="alert"]')).not.toBeNull();
    expect(el.querySelector<HTMLInputElement>('input[type="number"]')!.value).toBe('3');
    expect(changed).not.toHaveBeenCalled();
    await click('form button[type="submit"]');
    expect(api.changeServings).toHaveBeenLastCalledWith('2026-12-07', 'monday', 'lunch', 'p1', 3);
    expect(changed).toHaveBeenCalled();
    expect(el.querySelector('[role="alert"]')).toBeNull();
  });

  it('replaces a recipe through the picker', async () => {
    const api = {
      recipes: vi.fn().mockResolvedValue({ items: [{ id: 'r9', name: 'Paella', servings: 4 }] }),
      replace: vi.fn().mockResolvedValue(planned({ recipeId: 'r9', name: 'Paella' })),
    };
    const { click, changed } = await create(api, lunch(planned()));
    await click('.planned-actions button', 1);
    await click('.picker-results button');
    expect(api.replace).toHaveBeenCalledWith('2026-12-07', 'monday', 'lunch', 'p1', 'r9');
    expect(changed).toHaveBeenCalled();
  });

  it('asks for confirmation before removing', async () => {
    const api = { remove: vi.fn().mockResolvedValue(undefined) };
    const { el, click, changed } = await create(api, lunch(planned()));
    await click('.planned-actions button', 2);
    expect(api.remove).not.toHaveBeenCalled();
    expect(el.textContent).toContain('¿Quitar «Lentejas»');
    await click('.menu-panel.notice button', 1);
    expect(api.remove).not.toHaveBeenCalled();
    await click('.planned-actions button', 2);
    await click('.menu-panel.notice button', 0);
    expect(api.remove).toHaveBeenCalledWith('2026-12-07', 'monday', 'lunch', 'p1');
    expect(changed).toHaveBeenCalled();
  });

  it('shows translated API errors, never server prose, and reloads stale state', async () => {
    const api = {
      recipes: vi.fn().mockResolvedValue({ items: [{ id: 'r9', name: 'Paella', servings: 4 }] }),
      add: vi
        .fn()
        .mockRejectedValueOnce(
          new HttpErrorResponse({
            status: 409,
            error: { code: 'menu.recipeAlreadyInMeal', detail: 'Server prose' },
          }),
        )
        .mockRejectedValueOnce(
          new HttpErrorResponse({
            status: 409,
            error: { code: 'menu.weekReadOnly', detail: 'Server prose' },
          }),
        ),
    };
    const { el, click, changed } = await create(api, lunch());
    await click('.add-recipe');
    await click('.picker-results button');
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('ya está en esta comida');
    expect(el.textContent).not.toContain('Server prose');
    expect(changed).not.toHaveBeenCalled();
    await click('.picker-results button');
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('no se puede modificar');
    expect(changed).toHaveBeenCalled();
  });

  it('warns without blocking about servings above the household and hidden recipes', async () => {
    const { el } = await create(
      {},
      lunch(planned({ servings: 5, exceedsHouseholdSize: true, recipeHidden: true })),
    );
    expect(el.querySelector('.exceeds-warning')?.textContent).toContain('más raciones');
    const hidden = el.querySelector('.hidden-warning')!;
    expect(hidden.textContent).toContain('oculta');
    expect(hidden.querySelector('a')?.getAttribute('href')).toBe('/recipes/r1');
    expect(el.querySelectorAll('.planned-actions button').length).toBe(3);
  });
});
