import { Component, inject } from '@angular/core';
import { I18n } from '../i18n/i18n';

@Component({
  selector: 'app-menu-page',
  template: `<h1>{{ i18n.t('menu.title') }}</h1>
    <p>{{ i18n.t('menu.placeholder') }}</p>`,
})
export class MenuPage {
  readonly i18n = inject(I18n);
}
