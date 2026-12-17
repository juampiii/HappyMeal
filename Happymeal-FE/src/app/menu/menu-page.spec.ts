import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter, Router } from '@angular/router';
import { MenuPage, shiftWeek, weekFromQuery } from './menu-page';
import { MenuWeek, Menus, mondayOf } from './menu';

function week(weekStart: string, isPast = false): MenuWeek {
  const days = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday'] as const;
  return {
    weekStart,
    isPast,
    householdSize: 2,
    days: days.map((day, index) => ({
      day,
      date: shiftWeek(weekStart, 0).slice(0, 8) + String(index + 1).padStart(2, '0'),
      meals: [
        {
          mealType: 'lunch' as const,
          plannedRecipes:
            index === 0
              ? [
                  {
                    id: 'p1',
                    recipeId: 'r1',
                    name: 'Lentejas',
                    servings: 1,
                    exceedsHouseholdSize: false,
                    recipeHidden: false,
                  },
                ]
              : [],
        },
        { mealType: 'dinner' as const, plannedRecipes: [] },
      ],
    })),
  };
}

describe('MenuPage', () => {
  const current = mondayOf(new Date());
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  async function create(api: { week: ReturnType<typeof vi.fn> }, url = '/menu') {
    await TestBed.configureTestingModule({
      imports: [MenuPage],
      providers: [
        provideRouter([{ path: 'menu', component: MenuPage }]),
        { provide: Menus, useValue: api },
      ],
    }).compileComponents();
    const router = TestBed.inject(Router);
    await router.navigateByUrl(url);
    const fixture = TestBed.createComponent(MenuPage);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return { fixture, router, el: fixture.nativeElement as HTMLElement };
  }

  it('computes weeks from the URL and shifts them', () => {
    expect(weekFromQuery(null, new Date(2026, 11, 9))).toBe('2026-12-07');
    expect(weekFromQuery('2026-12-09')).toBe('2026-12-07');
    expect(weekFromQuery('nonsense', new Date(2026, 11, 9))).toBe('2026-12-07');
    expect(weekFromQuery('2026-02-31', new Date(2026, 11, 9))).toBe('2026-12-07');
    expect(shiftWeek('2026-12-28', 1)).toBe('2027-01-04');
    expect(shiftWeek('2026-12-07', -1)).toBe('2026-11-30');
  });

  it('shows the current week with five days, two meals and the planned recipes', async () => {
    const api = { week: vi.fn().mockResolvedValue(week(current)) };
    const { el, fixture } = await create(api);
    expect(api.week).toHaveBeenCalledWith(current);
    expect(el.querySelectorAll('.menu-day').length).toBe(5);
    expect(el.querySelectorAll('.menu-meal').length).toBe(10);
    expect(el.textContent).toContain('Lunes');
    expect(el.textContent).toContain('Lentejas');
    expect(el.textContent).toContain('1 ración');
    expect(el.textContent).toContain('Nada planificado');
    expect(el.querySelector('.past-week')).toBeNull();
    fixture.componentInstance.i18n.setLanguage('en');
    fixture.detectChanges();
    expect(el.textContent).toContain('Monday');
    expect(el.textContent).toContain('1 serving');
    expect(el.textContent).toContain('Nothing planned');
  });

  it('reads the week from the URL and navigates with it', async () => {
    const api = { week: vi.fn().mockImplementation((w: string) => Promise.resolve(week(w))) };
    // Weeks relative to today, far from it: a fixed date becomes the current week one day,
    // and the current week is navigated to without a query parameter.
    const start = shiftWeek(current, -10);
    const { fixture, router, el } = await create(api, `/menu?week=${start}`);
    expect(api.week).toHaveBeenCalledWith(start);
    const buttons = el.querySelectorAll<HTMLButtonElement>('.week-nav button');
    buttons[2].click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(router.url).toBe(`/menu?week=${shiftWeek(start, 1)}`);
    expect(api.week).toHaveBeenLastCalledWith(shiftWeek(start, 1));
    buttons[0].click();
    await fixture.whenStable();
    buttons[0].click();
    await fixture.whenStable();
    expect(router.url).toBe(`/menu?week=${shiftWeek(start, -1)}`);
    buttons[1].click();
    await fixture.whenStable();
    expect(router.url).toBe('/menu');
    expect(api.week).toHaveBeenLastCalledWith(current);
  });

  it('links each day to its day view keeping the week', async () => {
    const api = { week: vi.fn().mockImplementation((w: string) => Promise.resolve(week(w))) };
    const { el } = await create(api, '/menu?week=2026-11-30');
    const links = Array.from(el.querySelectorAll('.day-link')).map((a) => a.getAttribute('href'));
    expect(links.length).toBe(5);
    expect(links[1]).toBe('/menu/day/tuesday?week=2026-11-30');
  });

  it('marks past weeks as read only', async () => {
    const api = { week: vi.fn().mockResolvedValue(week('2020-01-06', true)) };
    const { el } = await create(api, '/menu?week=2020-01-06');
    expect(el.querySelector('.past-week')?.textContent).toContain('solo lectura');
    expect(el.querySelectorAll('.planned-recipe button').length).toBe(0);
  });

  it('shows a translated error with retry and does not show server prose', async () => {
    const api = {
      week: vi
        .fn()
        .mockRejectedValueOnce(new HttpErrorResponse({ status: 0 }))
        .mockResolvedValue(week(current)),
    };
    const { fixture, el } = await create(api);
    expect(el.querySelector('[role="alert"]')).not.toBeNull();
    expect(el.querySelectorAll('.menu-day').length).toBe(0);
    el.querySelector<HTMLButtonElement>('[role="alert"] button')!.click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')).toBeNull();
    expect(el.querySelectorAll('.menu-day').length).toBe(5);
  });

  it('shows the loading state while the week is pending', async () => {
    const api = { week: vi.fn().mockReturnValue(new Promise(() => {})) };
    const { el } = await create(api);
    expect(el.querySelector('[role="status"]')?.textContent).toContain('Cargando');
  });
});
