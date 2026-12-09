import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { I18n } from './i18n/i18n';
import { AuthSession } from './auth/auth-session';
import { createSignOut } from './auth/sign-out';
@Component({
  selector: 'app-root',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  template: ` <header>
      <a routerLink="/" class="brand"><span class="brand-icon">H</span> HappyMeal</a>
      @if (auth.isSignedIn()) {
        <nav [attr.aria-label]="i18n.t('nav.label')">
          <a
            routerLink="/"
            routerLinkActive="active"
            ariaCurrentWhenActive="page"
            [routerLinkActiveOptions]="{ exact: true }"
            >{{ i18n.t('nav.recipes') }}</a
          >
          <a routerLink="/menu" routerLinkActive="active" ariaCurrentWhenActive="page">{{
            i18n.t('nav.menu')
          }}</a>
        </nav>
      }
      <div class="header-tools">
        <span class="household">{{ i18n.t('app.recipeBook') }}</span>
        <label class="language-picker"
          >{{ i18n.t('app.language') }}
          <select [value]="i18n.language()" (change)="i18n.setLanguage($any($event.target).value)">
            <option value="es" lang="es">{{ i18n.t('language.es') }}</option>
            <option value="en" lang="en">{{ i18n.t('language.en') }}</option>
          </select>
        </label>
        @if (auth.isSignedIn()) {
          <button type="button" class="quiet sign-out" (click)="signOut()">
            {{ i18n.t('auth.signOut') }}
          </button>
        }
      </div>
    </header>
    <main><router-outlet /></main>
    <footer>{{ i18n.t('app.footer') }}</footer>`,
})
export class App {
  readonly i18n = inject(I18n);
  readonly auth = inject(AuthSession);
  readonly signOut = createSignOut();
}
