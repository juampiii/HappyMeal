import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { combineLatest } from 'rxjs';
import { ApiErrors } from '../api-errors';
import { I18n } from '../i18n/i18n';
import { TranslationKey } from '../i18n/messages';
import { MenuWeek, Menus, WeekDay, mondayOf } from './menu';
import { MenuMeal } from './menu-meal';
import { parseDate, weekFromQuery } from './menu-page';

const weekDays: WeekDay[] = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday'];

@Component({
  selector: 'app-menu-day-page',
  imports: [MenuMeal, RouterLink],
  template: `
    <section class="heading compact">
      <div>
        <h1>{{ i18n.t(dayKey()) }}</h1>
        @if (day(); as planned) {
          <p class="day-date">{{ dayDate(planned.date) }}</p>
        }
      </div>
    </section>
    <nav class="day-nav" [attr.aria-label]="i18n.t('menu.dayNavigation')">
      <a class="button quiet" routerLink="/menu" [queryParams]="{ week: weekQuery() }">{{
        i18n.t('menu.backToWeek')
      }}</a>
      @if (previous(); as target) {
        <a
          class="button quiet"
          [routerLink]="['/menu/day', target]"
          [queryParams]="{ week: weekQuery() }"
          >{{ i18n.t('menu.previousDay') }}</a
        >
      }
      @if (next(); as target) {
        <a
          class="button quiet"
          [routerLink]="['/menu/day', target]"
          [queryParams]="{ week: weekQuery() }"
          >{{ i18n.t('menu.nextDay') }}</a
        >
      }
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
      @if (day(); as planned) {
        <section class="menu-day">
          @for (meal of planned.meals; track meal.mealType) {
            <app-menu-meal
              [meal]="meal"
              [isPast]="menu.isPast"
              [weekStart]="menu.weekStart"
              [day]="planned.day"
              [householdSize]="menu.householdSize"
              (changed)="refresh()"
            />
          }
        </section>
      }
    }
  `,
  styles: `
    .day-date {
      margin: 0;
      color: #52645a;
    }
    .day-nav {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      margin-bottom: 16px;
    }
    .day-nav a {
      flex: 1 1 0;
      min-width: 0;
      text-align: center;
    }
    .menu-day {
      border: 1px solid var(--line);
      border-radius: 12px;
      padding: 12px 14px;
      background: #fff;
    }
  `,
})
export class MenuDayPage {
  private menus = inject(Menus);
  private apiErrors = inject(ApiErrors);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  readonly i18n = inject(I18n);

  weekStart = signal(mondayOf(new Date()));
  dayName = signal<WeekDay>('monday');
  week = signal<MenuWeek | null>(null);
  loading = signal(true);
  private failure = signal<unknown>(null);
  private requestId = 0;

  error = computed(() => (this.failure() === null ? '' : this.apiErrors.message(this.failure())));
  day = computed(() => this.week()?.days.find((d) => d.day === this.dayName()) ?? null);
  previous = computed(() => weekDays[weekDays.indexOf(this.dayName()) - 1] ?? null);
  next = computed(() => weekDays[weekDays.indexOf(this.dayName()) + 1] ?? null);

  constructor() {
    combineLatest([this.route.paramMap, this.route.queryParamMap])
      .pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(([params, query]) => {
        const day = params.get('day') as WeekDay;
        if (!weekDays.includes(day)) {
          void this.router.navigate(['/menu']);
          return;
        }
        this.dayName.set(day);
        const weekStart = weekFromQuery(query.get('week'));
        if (weekStart !== this.weekStart() || !this.week()) {
          this.weekStart.set(weekStart);
          void this.load();
        }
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

  /** Shows the server's current week after a change, without clearing the view. */
  async refresh() {
    const requestId = ++this.requestId;
    try {
      const week = await this.menus.week(this.weekStart());
      if (requestId === this.requestId) this.week.set(week);
    } catch (error) {
      if (requestId === this.requestId) this.failure.set(error);
    }
  }

  /** The `week` query parameter of links: absent for the current week. */
  weekQuery(): string | null {
    return this.weekStart() === mondayOf(new Date()) ? null : this.weekStart();
  }

  dayKey(): TranslationKey {
    return `menu.day.${this.dayName()}` as TranslationKey;
  }

  dayDate(date: string): string {
    return this.i18n.date(parseDate(date), { day: 'numeric', month: 'long' });
  }
}
