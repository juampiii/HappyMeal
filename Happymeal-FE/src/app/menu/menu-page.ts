import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { ApiErrors } from '../api-errors';
import { I18n } from '../i18n/i18n';
import { TranslationKey } from '../i18n/messages';
import { MenuWeek, Menus, formatWeekStart, mondayOf } from './menu';

function parseDate(value: string): Date {
  const [year, month, day] = value.split('-').map(Number);
  return new Date(year, month - 1, day);
}

/** The Monday of the week requested in the URL, or the current week when it is missing or invalid. */
export function weekFromQuery(value: string | null, today = new Date()): string {
  if (value && /^\d{4}-\d{2}-\d{2}$/.test(value)) {
    const date = parseDate(value);
    if (formatWeekStart(date) === value) return mondayOf(date);
  }
  return mondayOf(today);
}

export function shiftWeek(weekStart: string, weeks: number): string {
  const date = parseDate(weekStart);
  date.setDate(date.getDate() + weeks * 7);
  return formatWeekStart(date);
}

@Component({
  selector: 'app-menu-page',
  template: `
    <section class="heading compact">
      <div>
        <h1>{{ i18n.t('menu.title') }}</h1>
        <p class="week-range">{{ range() }}</p>
      </div>
    </section>
    <nav class="week-nav" [attr.aria-label]="i18n.t('menu.weekNavigation')">
      <button type="button" class="quiet" (click)="go(-1)">
        {{ i18n.t('menu.previousWeek') }}
      </button>
      <button type="button" class="quiet" [disabled]="isCurrent()" (click)="goCurrent()">
        {{ i18n.t('menu.currentWeek') }}
      </button>
      <button type="button" class="quiet" (click)="go(1)">{{ i18n.t('menu.nextWeek') }}</button>
    </nav>
    @if (loading()) {
      <p role="status">{{ i18n.t('menu.loading') }}</p>
    }
    @if (error()) {
      <div role="alert" class="notice error">
        {{ error() }}
        <button type="button" class="quiet" (click)="load()">{{ i18n.t('action.retry') }}</button>
      </div>
    }
    @if (week(); as menu) {
      @if (menu.isPast) {
        <p class="notice past-week">{{ i18n.t('menu.pastWeek') }}</p>
      }
      <div class="menu-days">
        @for (day of menu.days; track day.day) {
          <section class="menu-day" [attr.aria-labelledby]="'menu-day-' + day.day">
            <h2 [id]="'menu-day-' + day.day">
              {{ i18n.t(dayKey(day.day)) }}
              <span class="menu-date">{{ dayDate(day.date) }}</span>
            </h2>
            @for (meal of day.meals; track meal.mealType) {
              <div class="menu-meal" [attr.data-meal]="meal.mealType">
                <h3>{{ i18n.t(mealKey(meal.mealType)) }}</h3>
                @if (!meal.plannedRecipes.length) {
                  <p class="menu-empty">{{ i18n.t('menu.nothingPlanned') }}</p>
                }
                <ul>
                  @for (planned of meal.plannedRecipes; track planned.id) {
                    <li class="planned-recipe">
                      <span class="planned-name">{{ planned.name }}</span>
                      <span class="planned-servings">{{
                        i18n.count('menu.servings.one', 'menu.servings.other', planned.servings)
                      }}</span>
                      @if (!menu.isPast) {
                        <!-- Editing controls arrive with the editing step. -->
                      }
                    </li>
                  }
                </ul>
              </div>
            }
          </section>
        }
      </div>
    }
  `,
  styles: `
    .week-range {
      margin: 0;
      color: #52645a;
    }
    .week-nav {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      margin-bottom: 16px;
    }
    .week-nav button {
      flex: 1 1 0;
      min-width: 0;
    }
    .menu-days {
      display: grid;
      gap: 12px;
    }
    .menu-day {
      border: 1px solid var(--line);
      border-radius: 12px;
      padding: 12px 14px;
      background: #fff;
    }
    .menu-day h2 {
      margin: 0 0 8px;
      font-size: 1.1rem;
    }
    .menu-date {
      font-weight: 400;
      font-size: 0.9rem;
      color: #52645a;
      margin-left: 6px;
    }
    .menu-meal h3 {
      margin: 8px 0 4px;
      font-size: 0.85rem;
      text-transform: uppercase;
      letter-spacing: 0.04em;
      color: var(--green);
    }
    .menu-meal ul {
      list-style: none;
      margin: 0;
      padding: 0;
    }
    .menu-empty {
      margin: 0;
      color: #52645a;
    }
    .planned-recipe {
      display: flex;
      justify-content: space-between;
      gap: 8px;
      padding: 4px 0;
      overflow-wrap: anywhere;
    }
    .planned-servings {
      white-space: nowrap;
      color: #52645a;
    }
  `,
})
export class MenuPage {
  private menus = inject(Menus);
  private apiErrors = inject(ApiErrors);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  readonly i18n = inject(I18n);

  weekStart = signal(mondayOf(new Date()));
  week = signal<MenuWeek | null>(null);
  loading = signal(true);
  private failure = signal<unknown>(null);
  private requestId = 0;

  error = computed(() => (this.failure() === null ? '' : this.apiErrors.message(this.failure())));
  isCurrent = computed(() => this.weekStart() === mondayOf(new Date()));
  range = computed(() => {
    const start = parseDate(this.weekStart());
    const end = parseDate(shiftWeek(this.weekStart(), 0));
    end.setDate(end.getDate() + 4);
    const format: Intl.DateTimeFormatOptions = { day: 'numeric', month: 'long' };
    return this.i18n.t('menu.weekRange', {
      from: this.i18n.date(start, format),
      to: this.i18n.date(end, format),
    });
  });

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed(inject(DestroyRef))).subscribe((params) => {
      this.weekStart.set(weekFromQuery(params.get('week')));
      void this.load();
    });
  }

  async load() {
    const requestId = ++this.requestId;
    const weekStart = this.weekStart();
    this.loading.set(true);
    this.failure.set(null);
    this.week.set(null);
    try {
      const week = await this.menus.week(weekStart);
      if (requestId === this.requestId) this.week.set(week);
    } catch (error) {
      if (requestId === this.requestId) this.failure.set(error);
    } finally {
      if (requestId === this.requestId) this.loading.set(false);
    }
  }

  go(weeks: number) {
    void this.show(shiftWeek(this.weekStart(), weeks));
  }

  goCurrent() {
    void this.show(mondayOf(new Date()));
  }

  dayKey(day: string): TranslationKey {
    return `menu.day.${day}` as TranslationKey;
  }

  mealKey(meal: string): TranslationKey {
    return `menu.meal.${meal}` as TranslationKey;
  }

  dayDate(date: string): string {
    return this.i18n.date(parseDate(date), { day: 'numeric', month: 'short' });
  }

  private show(weekStart: string) {
    return this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { week: weekStart === mondayOf(new Date()) ? null : weekStart },
      queryParamsHandling: 'merge',
    });
  }
}
