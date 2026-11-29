import {
  AfterViewInit,
  Component,
  ElementRef,
  OnInit,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { I18n } from '../i18n/i18n';
import { AuthSession } from './auth-session';
import { GoogleIdentity, GoogleNotConfiguredError } from './google-identity';
import { apiErrorCode, isNetworkError } from './auth-errors';
import { noAccessPath } from './auth-routes';

type SignInFailure = 'invalidToken' | 'network' | 'other';
type GoogleState = 'loading' | 'ready' | 'loadFailed' | 'notConfigured';

@Component({
  selector: 'app-sign-in-page',
  template: `
    <section class="auth-card" aria-labelledby="sign-in-title">
      <h1 id="sign-in-title" #heading tabindex="-1">{{ i18n.t('signIn.title') }}</h1>
      <p>{{ i18n.t('signIn.intro') }}</p>
      <div role="status">{{ status() }}</div>
      @if (message(); as text) {
        <div role="alert" class="notice error">
          {{ text }}
          @if (googleState() === 'loadFailed') {
            <button type="button" class="quiet" (click)="retry()">
              {{ i18n.t('action.retry') }}
            </button>
          }
        </div>
      }
      <div
        #googleButton
        class="google-button"
        role="group"
        [class.busy]="signingIn()"
        [attr.aria-busy]="signingIn()"
        [attr.aria-label]="i18n.t('signIn.googleGroup')"
        [hidden]="googleState() !== 'ready'"
      ></div>
    </section>
  `,
})
export class SignInPage implements OnInit, AfterViewInit {
  readonly i18n = inject(I18n);
  private auth = inject(AuthSession);
  private google = inject(GoogleIdentity);
  private router = inject(Router);
  private heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private googleButton = viewChild.required<ElementRef<HTMLElement>>('googleButton');
  private redirecting = false;
  private starting = false;

  readonly googleState = signal<GoogleState>('loading');
  readonly signingIn = signal(false);
  private failure = signal<SignInFailure | null>(null);
  readonly status = computed(() => {
    if (this.signingIn()) return this.i18n.t('signIn.signingIn');
    return this.googleState() === 'loading' ? this.i18n.t('signIn.loading') : '';
  });
  readonly message = computed(() => {
    if (this.googleState() === 'notConfigured') return this.i18n.t('signIn.notConfigured');
    if (this.googleState() === 'loadFailed') return this.i18n.t('signIn.loadFailed');
    switch (this.failure()) {
      case 'invalidToken':
        return this.i18n.t('auth.invalidGoogleToken');
      case 'network':
        return this.i18n.t('error.network');
      case 'other':
        return this.i18n.t('error.generic');
      default:
        return '';
    }
  });

  ngOnInit() {
    if (this.auth.isSignedIn()) {
      this.redirecting = true;
      void this.router.navigateByUrl('/');
    }
  }

  ngAfterViewInit() {
    if (this.redirecting) return;
    this.heading().nativeElement.focus();
    void this.start();
  }

  /** Retries after a failed load. The retry button disappears, so focus moves to the heading. */
  retry() {
    this.heading().nativeElement.focus();
    return this.start();
  }

  /** Loads Google sign-in and renders its button. Ignored while a load is already running. */
  async start() {
    if (this.starting) return;
    this.starting = true;
    this.googleState.set('loading');
    try {
      await this.google.initialize((idToken) => void this.signIn(idToken));
      await this.google.renderButton(this.googleButton().nativeElement, {
        text: 'signin_with',
        width: 280,
      });
      this.googleState.set('ready');
    } catch (error: unknown) {
      this.googleState.set(
        error instanceof GoogleNotConfiguredError ? 'notConfigured' : 'loadFailed',
      );
    } finally {
      this.starting = false;
    }
  }

  private async signIn(idToken: string) {
    if (this.signingIn()) return;
    this.signingIn.set(true);
    this.failure.set(null);
    try {
      await this.auth.signInWithGoogle(idToken);
      await this.router.navigateByUrl('/');
    } catch (error: unknown) {
      const code = apiErrorCode(error);
      if (code === 'auth.notMember') {
        await this.router.navigateByUrl(`/${noAccessPath}`);
      } else if (code === 'auth.invalidGoogleToken') {
        this.failure.set('invalidToken');
      } else {
        this.failure.set(isNetworkError(error) ? 'network' : 'other');
      }
    } finally {
      this.signingIn.set(false);
    }
  }
}
