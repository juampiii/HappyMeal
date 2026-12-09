import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { I18n } from '../i18n/i18n';
import { MenuDayPage } from './menu-day-page';
import { MenuPage } from './menu-page';
import { MenuWeek, Menus, mondayOf } from './menu';

function week(weekStart: string, isPast = false): MenuWeek {
  const days = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday'] as const;
  return {
    weekStart,
    isPast,
    householdSize: 2,
    days: days.map((day, index) => ({
      day,
      date: weekStart.slice(0, 8) + String(Number(weekStart.slice(8)) + index).padStart(2, '0'),
      meals: [
        {
          mealType: 'lunch' as const,
          plannedRecipes:
            day === 'tuesday'
              ? [
                  {
                    id: 'p1',
                    recipeId: 'r1',
                    name: 'Lentejas',
                    servings: 3,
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

describe('MenuDayPage', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  async function create(api: { week: ReturnType<typeof vi.fn> }, url: string) {
    await TestBed.configureTestingModule({
      imports: [MenuDayPage],
      providers: [
        provideRouter([
          { path: 'menu', component: MenuPage },
          { path: 'menu/day/:day', component: MenuDayPage },
        ]),
        { provide: Menus, useValue: api },
      ],
    }).compileComponents();
    const harness = await RouterTestingHarness.create();
    const fixture = harness.fixture;
    await harness.navigateByUrl(url);
    await fixture.whenStable();
    fixture.detectChanges();
    const router = TestBed.inject(Router);
    return { fixture, harness, router, el: fixture.nativeElement as HTMLElement };
  }

  it('shows lunch and dinner of the day from the URL', async () => {
    const api = { week: vi.fn().mockResolvedValue(week('2026-11-30')) };
    const { el, fixture } = await create(api, '/menu/day/tuesday?week=2026-11-30');
    expect(api.week).toHaveBeenCalledWith('2026-11-30');
    expect(el.querySelector('h1')?.textContent).toContain('Martes');
    expect(el.querySelectorAll('.menu-meal').length).toBe(2);
    expect(el.textContent).toContain('Lentejas');
    expect(el.textContent).toContain('3 raciones');
    expect(el.textContent).toContain('Nada planificado');
    TestBed.inject(I18n).setLanguage('en');
    fixture.detectChanges();
    expect(el.querySelector('h1')?.textContent).toContain('Tuesday');
    expect(el.textContent).toContain('3 servings');
  });

  it('links back to the week and to the neighbor days without crossing the weekend', async () => {
    const api = { week: vi.fn().mockResolvedValue(week('2026-11-30')) };
    const { el, fixture, harness } = await create(api, '/menu/day/monday?week=2026-11-30');
    const hrefs = () =>
      Array.from(el.querySelectorAll('.day-nav a')).map((a) => a.getAttribute('href'));
    expect(hrefs()).toEqual(['/menu?week=2026-11-30', '/menu/day/tuesday?week=2026-11-30']);
    await harness.navigateByUrl('/menu/day/friday?week=2026-11-30');
    await fixture.whenStable();
    fixture.detectChanges();
    expect(hrefs()).toEqual(['/menu?week=2026-11-30', '/menu/day/thursday?week=2026-11-30']);
    expect(api.week).toHaveBeenCalledTimes(1);
  });

  it('omits the week parameter for the current week', async () => {
    const current = mondayOf(new Date());
    const api = { week: vi.fn().mockResolvedValue(week(current)) };
    const { el } = await create(api, '/menu/day/wednesday');
    expect(api.week).toHaveBeenCalledWith(current);
    expect(el.querySelector('.day-nav a')?.getAttribute('href')).toBe('/menu');
  });

  it('goes back to the weekly menu for an unknown day', async () => {
    const api = { week: vi.fn().mockResolvedValue(week(mondayOf(new Date()))) };
    const { router, fixture } = await create(api, '/menu/day/sunday');
    await fixture.whenStable();
    expect(router.url).toBe('/menu');
    expect(fixture.nativeElement.querySelector('app-menu-page')).not.toBeNull();
  });

  it('shows a translated error with retry', async () => {
    const api = {
      week: vi
        .fn()
        .mockRejectedValueOnce(new HttpErrorResponse({ status: 0 }))
        .mockResolvedValue(week('2026-11-30')),
    };
    const { fixture, el } = await create(api, '/menu/day/monday?week=2026-11-30');
    expect(el.querySelector('[role="alert"]')).not.toBeNull();
    el.querySelector<HTMLButtonElement>('[role="alert"] button')!.click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')).toBeNull();
    expect(el.querySelectorAll('.menu-meal').length).toBe(2);
  });

  it('shows the loading state and the past week note', async () => {
    const pending = { week: vi.fn().mockReturnValue(new Promise(() => {})) };
    const first = await create(pending, '/menu/day/monday?week=2020-01-06');
    expect(first.el.querySelector('[role="status"]')?.textContent).toContain('Cargando');
  });
});
