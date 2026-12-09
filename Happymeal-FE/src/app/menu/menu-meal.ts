import { NgTemplateOutlet } from '@angular/common';
import {
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { ApiErrors } from '../api-errors';
import { I18n } from '../i18n/i18n';
import { TranslationKey } from '../i18n/messages';
import { MenuRecipe, Menus, PlannedMeal, PlannedRecipe, WeekDay } from './menu';

type Panel =
  | { kind: 'add' }
  | { kind: 'servings'; id: string }
  | { kind: 'replace'; id: string }
  | { kind: 'remove'; id: string };

/** One meal of a day with its planned recipes and, while the week is editable, its editing controls. */
@Component({
  selector: 'app-menu-meal',
  imports: [ReactiveFormsModule, RouterLink, NgTemplateOutlet],
  template: `
    <div class="menu-meal" [attr.data-meal]="meal().mealType">
      <h3>{{ i18n.t(mealKey()) }}</h3>
      @if (!meal().plannedRecipes.length) {
        <p class="menu-empty">{{ i18n.t('menu.nothingPlanned') }}</p>
      }
      <ul>
        @for (planned of meal().plannedRecipes; track planned.id) {
          <li class="planned-recipe">
            <div class="planned-line">
              <span class="planned-name">{{ planned.name }}</span>
              <span class="planned-servings">{{
                i18n.count('menu.servings.one', 'menu.servings.other', planned.servings)
              }}</span>
            </div>
            @if (planned.exceedsHouseholdSize) {
              <p class="planned-warning exceeds-warning">
                {{ i18n.t('menu.exceedsHousehold', { count: i18n.number(householdSize()) }) }}
              </p>
            }
            @if (planned.recipeHidden) {
              <p class="planned-warning hidden-warning">
                {{ i18n.t('menu.recipeHidden') }}
                <a [routerLink]="['/recipes', planned.recipeId]">{{ i18n.t('menu.readRecipe') }}</a>
              </p>
            }
            @if (!isPast()) {
              <div class="planned-actions">
                <button
                  type="button"
                  class="quiet"
                  [disabled]="busy()"
                  [attr.aria-label]="i18n.t('menu.changeServingsFor', { name: planned.name })"
                  [attr.data-trigger]="'servings-' + planned.id"
                  (click)="openServings(planned)"
                >
                  {{ i18n.t('menu.changeServings') }}
                </button>
                <button
                  type="button"
                  class="quiet"
                  [disabled]="busy()"
                  [attr.aria-label]="i18n.t('menu.replaceFor', { name: planned.name })"
                  [attr.data-trigger]="'replace-' + planned.id"
                  (click)="openReplace(planned)"
                >
                  {{ i18n.t('menu.replace') }}
                </button>
                <button
                  type="button"
                  class="quiet danger"
                  [disabled]="busy()"
                  [attr.aria-label]="i18n.t('menu.removeFor', { name: planned.name })"
                  [attr.data-trigger]="'remove-' + planned.id"
                  (click)="askToRemove(planned)"
                >
                  {{ i18n.t('menu.remove') }}
                </button>
              </div>
              @if (isPanel('servings', planned.id)) {
                <form class="menu-panel" [formGroup]="form" (ngSubmit)="saveServings(planned)">
                  <label [for]="uid + '-servings'">{{ i18n.t('menu.servingsLabel') }}</label>
                  <input
                    [id]="uid + '-servings'"
                    type="number"
                    inputmode="numeric"
                    min="1"
                    formControlName="servings"
                    data-autofocus
                    [attr.aria-invalid]="servingsError() ? 'true' : null"
                    [attr.aria-describedby]="servingsError() ? uid + '-servings-error' : null"
                  />
                  <button type="submit" [disabled]="busy()">
                    {{ i18n.t('menu.saveServings') }}
                  </button>
                  <button type="button" class="quiet" [disabled]="busy()" (click)="close()">
                    {{ i18n.t('action.cancel') }}
                  </button>
                  @if (servingsError()) {
                    <p class="field-error" role="alert" [id]="uid + '-servings-error'">
                      {{ servingsError() }}
                    </p>
                  }
                </form>
              }
              @if (isPanel('remove', planned.id)) {
                <section class="menu-panel notice" [attr.aria-label]="i18n.t('menu.remove')">
                  <p>{{ i18n.t('menu.confirmRemoveTitle', { name: planned.name }) }}</p>
                  <button
                    type="button"
                    data-autofocus
                    [disabled]="busy()"
                    (click)="remove(planned)"
                  >
                    {{ i18n.t('menu.confirmRemove') }}
                  </button>
                  <button type="button" class="quiet" [disabled]="busy()" (click)="close()">
                    {{ i18n.t('action.cancel') }}
                  </button>
                </section>
              }
              @if (isPanel('replace', planned.id)) {
                <ng-container
                  [ngTemplateOutlet]="picker"
                  [ngTemplateOutletContext]="{ planned: planned }"
                />
              }
            }
          </li>
        }
      </ul>
      @if (!isPast()) {
        <button
          type="button"
          class="quiet add-recipe"
          [disabled]="busy()"
          [attr.aria-expanded]="isPanel('add')"
          [attr.aria-label]="
            i18n.t('menu.addTo', { meal: i18n.t(mealKey()), day: i18n.t(dayKey()) })
          "
          data-trigger="add"
          (click)="openAdd()"
        >
          {{ i18n.t('menu.add') }}
        </button>
        @if (isPanel('add')) {
          <ng-container [ngTemplateOutlet]="picker" [ngTemplateOutletContext]="{ planned: null }" />
        }
      }
      @if (error()) {
        <p class="notice error" role="alert">{{ error() }}</p>
      }
      @if (status()) {
        <p class="notice" role="status">{{ i18n.t(status()!) }}</p>
      }
    </div>
    <ng-template #picker let-planned="planned">
      <section class="menu-panel picker" [attr.aria-label]="i18n.t('menu.pickerTitle')">
        <form [formGroup]="form" (ngSubmit)="search()" role="search">
          <label [for]="uid + '-name'">{{ i18n.t('menu.pickerSearchLabel') }}</label>
          <input [id]="uid + '-name'" type="search" formControlName="name" data-autofocus />
          <button type="submit" class="quiet" [disabled]="searching()">
            {{ i18n.t('menu.pickerSearch') }}
          </button>
          @if (!planned) {
            <label [for]="uid + '-add-servings'">{{ i18n.t('menu.servingsLabel') }}</label>
            <input
              [id]="uid + '-add-servings'"
              type="number"
              inputmode="numeric"
              min="1"
              formControlName="servings"
              [attr.aria-invalid]="servingsError() ? 'true' : null"
              [attr.aria-describedby]="
                servingsError() ? uid + '-hint ' + uid + '-servings-error' : uid + '-hint'
              "
            />
            <p class="hint" [id]="uid + '-hint'">
              {{ i18n.t('menu.servingsHint', { count: i18n.number(householdSize()) }) }}
            </p>
            @if (servingsError()) {
              <p class="field-error" role="alert" [id]="uid + '-servings-error'">
                {{ servingsError() }}
              </p>
            }
          }
        </form>
        @if (searching()) {
          <p role="status">{{ i18n.t('menu.pickerLoading') }}</p>
        } @else if (!results().length && !failed()) {
          <p class="menu-empty">{{ i18n.t('menu.pickerEmpty') }}</p>
        }
        <ul [attr.aria-label]="i18n.t('menu.pickerResults')" class="picker-results">
          @for (recipe of results(); track recipe.id) {
            <li>
              <span class="planned-name">{{ recipe.name }}</span>
              <button
                type="button"
                [disabled]="busy()"
                [attr.aria-label]="i18n.t('menu.pickerChooseFor', { name: recipe.name })"
                (click)="choose(recipe, planned)"
              >
                {{ i18n.t('menu.pickerChoose') }}
              </button>
            </li>
          }
        </ul>
        <button type="button" class="quiet" [disabled]="busy()" (click)="close()">
          {{ i18n.t('action.cancel') }}
        </button>
      </section>
    </ng-template>
  `,
  styles: `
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
      padding: 4px 0;
      overflow-wrap: anywhere;
    }
    .planned-line {
      display: flex;
      justify-content: space-between;
      gap: 8px;
    }
    .planned-actions,
    .menu-panel {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px;
      margin: 6px 0;
    }
    .menu-panel.picker {
      display: block;
    }
    .menu-panel.picker form {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px;
    }
    .menu-panel input {
      min-width: 0;
      max-width: 100%;
    }
    .picker-results li {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 8px;
      padding: 4px 0;
    }
    .planned-warning {
      margin: 2px 0;
      font-size: 0.9rem;
      color: #8a5a00;
    }
    .hint {
      flex-basis: 100%;
      margin: 0;
      font-size: 0.85rem;
      color: #52645a;
    }
    .field-error {
      flex-basis: 100%;
      margin: 0;
      font-size: 0.9rem;
      color: #8b3927;
    }
    .menu-meal .notice {
      margin: 8px 0;
      padding: 8px 12px;
    }
    .add-recipe {
      margin-top: 6px;
    }
    .planned-servings {
      white-space: nowrap;
      color: #52645a;
    }
  `,
})
export class MenuMeal {
  private menus = inject(Menus);
  private apiErrors = inject(ApiErrors);
  private host = inject<ElementRef<HTMLElement>>(ElementRef);
  private injector = inject(Injector);
  readonly i18n = inject(I18n);
  meal = input.required<PlannedMeal>();
  isPast = input(false);
  weekStart = input('');
  day = input<WeekDay>('monday');
  householdSize = input(1);
  /** Emitted after a change (or a stale-state error) so the view reloads the week from the server. */
  changed = output<void>();

  readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true }),
    servings: new FormControl<string | number | null>(null),
  });
  readonly panel = signal<Panel | null>(null);
  readonly results = signal<MenuRecipe[]>([]);
  readonly searching = signal(false);
  readonly busy = signal(false);
  private failure = signal<unknown>(null);
  readonly validation = signal(false);
  readonly status = signal<TranslationKey | null>(null);
  private searchId = 0;

  readonly failed = computed(() => this.failure() !== null);
  /** The servings message that belongs to the servings field: client validation or an API field error. */
  readonly servingsError = computed(() => {
    if (this.validation()) return this.i18n.t('menu.servingsInvalid');
    return this.failure() === null
      ? ''
      : this.apiErrors.fieldMessages(this.failure(), 'servings').join(' ');
  });
  /** Errors that do not belong to a field. */
  readonly error = computed(() =>
    this.failure() === null || this.servingsError() ? '' : this.apiErrors.message(this.failure()),
  );

  get uid() {
    return `meal-${this.day()}-${this.meal().mealType}`;
  }

  mealKey(): TranslationKey {
    return `menu.meal.${this.meal().mealType}` as TranslationKey;
  }

  dayKey(): TranslationKey {
    return `menu.day.${this.day()}` as TranslationKey;
  }

  isPanel(kind: Panel['kind'], id?: string): boolean {
    const panel = this.panel();
    return (
      !!panel && panel.kind === kind && (id === undefined || ('id' in panel && panel.id === id))
    );
  }

  openAdd() {
    this.open({ kind: 'add' });
    this.form.reset({ name: '', servings: null });
    void this.search();
    this.focus('[data-autofocus]');
  }

  openReplace(planned: PlannedRecipe) {
    this.open({ kind: 'replace', id: planned.id });
    this.form.reset({ name: '', servings: null });
    void this.search();
    this.focus('[data-autofocus]');
  }

  openServings(planned: PlannedRecipe) {
    this.open({ kind: 'servings', id: planned.id });
    this.form.reset({ name: '', servings: planned.servings });
    this.focus('[data-autofocus]');
  }

  askToRemove(planned: PlannedRecipe) {
    this.open({ kind: 'remove', id: planned.id });
    this.focus('[data-autofocus]');
  }

  close() {
    const trigger = this.triggerOf(this.panel());
    this.searchId++;
    this.searching.set(false);
    this.panel.set(null);
    this.clearFeedback();
    this.focus(trigger);
  }

  private triggerOf(panel: Panel | null): string {
    return panel && panel.kind !== 'add'
      ? `[data-trigger="${panel.kind}-${panel.id}"]`
      : '[data-trigger="add"]';
  }

  /** Moves focus once the view has rendered; falls back to the add button if the target is gone. */
  private focus(selector: string) {
    afterNextRender(
      () => {
        const root = this.host.nativeElement;
        const target =
          root.querySelector<HTMLElement>(selector) ??
          root.querySelector<HTMLElement>('[data-trigger="add"]');
        target?.focus();
      },
      { injector: this.injector },
    );
  }

  async search() {
    const searchId = ++this.searchId;
    this.searching.set(true);
    try {
      const { items } = await this.menus.recipes(this.form.controls.name.value);
      if (searchId === this.searchId) this.results.set(items);
    } catch (error) {
      if (searchId === this.searchId) {
        this.results.set([]);
        this.failure.set(error);
      }
    } finally {
      if (searchId === this.searchId) this.searching.set(false);
    }
  }

  /** Servings typed by the member: null when empty, NaN when invalid. */
  private typedServings(): number | null {
    const raw = this.form.controls.servings.value;
    if (raw === null || raw === undefined || String(raw).trim() === '') return null;
    const text = String(raw).trim();
    const value = Number(text);
    return /^-?\d+$/.test(text) && Number.isSafeInteger(value) && value >= 1 ? value : NaN;
  }

  async choose(recipe: MenuRecipe, planned: PlannedRecipe | null) {
    const servings = planned ? null : this.typedServings();
    if (Number.isNaN(servings)) {
      this.clearFeedback();
      this.validation.set(true);
      return;
    }
    await this.run(
      planned
        ? () => this.menus.replace(this.weekStart(), this.day(), this.type(), planned.id, recipe.id)
        : () =>
            this.menus.add(
              this.weekStart(),
              this.day(),
              this.type(),
              recipe.id,
              servings ?? undefined,
            ),
      planned ? 'menu.replaced' : 'menu.added',
    );
  }

  async saveServings(planned: PlannedRecipe) {
    const servings = this.typedServings();
    if (servings === null || Number.isNaN(servings)) {
      this.clearFeedback();
      this.validation.set(true);
      return;
    }
    await this.run(
      () =>
        this.menus.changeServings(this.weekStart(), this.day(), this.type(), planned.id, servings),
      'menu.updated',
    );
  }

  async remove(planned: PlannedRecipe) {
    await this.run(
      () => this.menus.remove(this.weekStart(), this.day(), this.type(), planned.id),
      'menu.removed',
    );
  }

  private type() {
    return this.meal().mealType;
  }

  private open(panel: Panel) {
    this.clearFeedback();
    this.results.set([]);
    this.panel.set(panel);
  }

  private clearFeedback() {
    this.failure.set(null);
    this.validation.set(false);
    this.status.set(null);
  }

  /** Runs a change; on failure the panel and the typed input stay as they were. */
  private async run(action: () => Promise<unknown>, done: TranslationKey) {
    this.clearFeedback();
    this.busy.set(true);
    const panel = this.panel();
    try {
      await action();
      this.panel.set(null);
      this.focus(panel?.kind === 'remove' ? '[data-trigger="add"]' : this.triggerOf(panel));
      this.status.set(done);
      this.changed.emit();
    } catch (error) {
      this.failure.set(error);
      const code = error instanceof HttpErrorResponse ? error.error?.code : undefined;
      if (code === 'menu.weekReadOnly' || code === 'menu.plannedRecipeNotFound') {
        this.changed.emit();
      }
    } finally {
      this.busy.set(false);
    }
  }
}
