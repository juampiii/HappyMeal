import { AfterViewInit, Component, ElementRef, inject, viewChild } from '@angular/core';
import { I18n } from '../i18n/i18n';
import { createSignOut } from './sign-out';

/** Shown when the Google account is valid but is not a member of the household. */
@Component({
  selector: 'app-no-access-page',
  template: `
    <section class="auth-card" aria-labelledby="no-access-title">
      <h1 id="no-access-title" #heading tabindex="-1">{{ i18n.t('noAccess.title') }}</h1>
      <p>{{ i18n.t('noAccess.text') }}</p>
      <button type="button" (click)="useAnotherAccount()">{{ i18n.t('noAccess.action') }}</button>
    </section>
  `,
})
export class NoAccessPage implements AfterViewInit {
  readonly i18n = inject(I18n);
  private heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private signOut = createSignOut();

  ngAfterViewInit() {
    this.heading().nativeElement.focus();
  }

  useAnotherAccount() {
    return this.signOut();
  }
}
