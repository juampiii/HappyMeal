import { Component, inject, input } from '@angular/core';
import { I18n } from '../i18n/i18n';
import { TranslationKey } from '../i18n/messages';
import { PlannedMeal } from './menu';

/** One meal of a day with its planned recipes; shared by the weekly and the day views. */
@Component({
  selector: 'app-menu-meal',
  template: `
    <div class="menu-meal" [attr.data-meal]="meal().mealType">
      <h3>{{ i18n.t(mealKey()) }}</h3>
      @if (!meal().plannedRecipes.length) {
        <p class="menu-empty">{{ i18n.t('menu.nothingPlanned') }}</p>
      }
      <ul>
        @for (planned of meal().plannedRecipes; track planned.id) {
          <li class="planned-recipe">
            <span class="planned-name">{{ planned.name }}</span>
            <span class="planned-servings">{{
              i18n.count('menu.servings.one', 'menu.servings.other', planned.servings)
            }}</span>
            @if (!isPast()) {
              <!-- Editing controls arrive with the editing step. -->
            }
          </li>
        }
      </ul>
    </div>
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
export class MenuMeal {
  readonly i18n = inject(I18n);
  meal = input.required<PlannedMeal>();
  isPast = input(false);

  mealKey(): TranslationKey {
    return `menu.meal.${this.meal().mealType}` as TranslationKey;
  }
}
