import { DOCUMENT, Injectable, inject } from '@angular/core';
import { GOOGLE_CLIENT_ID, isGoogleClientIdConfigured } from './auth-config';

export const googleScriptUrl = 'https://accounts.google.com/gsi/client';

export interface GoogleCredentialResponse {
  credential: string;
}
export interface GoogleButtonOptions {
  type?: 'standard' | 'icon';
  theme?: 'outline' | 'filled_blue' | 'filled_black';
  size?: 'large' | 'medium' | 'small';
  text?: 'signin_with' | 'signup_with' | 'continue_with' | 'signin';
  shape?: 'rectangular' | 'pill';
  width?: number;
  locale?: string;
}
/** The small part of Google Identity Services used here (loaded by script, no npm package). */
export interface GoogleAccountsId {
  initialize(config: {
    client_id: string;
    callback: (response: GoogleCredentialResponse) => void;
    auto_select?: boolean;
  }): void;
  renderButton(parent: HTMLElement, options: GoogleButtonOptions): void;
  prompt(): void;
  disableAutoSelect(): void;
}
/** The Google client id is empty or still the placeholder: sign-in cannot work. */
export class GoogleNotConfiguredError extends Error {
  constructor() {
    super('The Google client id is not configured');
    this.name = 'GoogleNotConfiguredError';
  }
}
type GoogleWindow = Window & { google?: { accounts?: { id?: GoogleAccountsId } } };

@Injectable({ providedIn: 'root' })
export class GoogleIdentity {
  private document = inject(DOCUMENT);
  private clientId = inject(GOOGLE_CLIENT_ID);
  private loading: Promise<GoogleAccountsId> | null = null;

  /** Loads the Google script once. A failed load can be retried by calling again. */
  load(): Promise<GoogleAccountsId> {
    this.loading ??= this.loadScript().catch((error: unknown) => {
      this.loading = null;
      throw error;
    });
    return this.loading;
  }

  /** Initializes Google sign-in; `onCredential` receives the Google ID token. */
  async initialize(onCredential: (idToken: string) => void): Promise<GoogleAccountsId> {
    if (!isGoogleClientIdConfigured(this.clientId)) throw new GoogleNotConfiguredError();
    const id = await this.load();
    id.initialize({
      client_id: this.clientId,
      callback: (response) => onCredential(response.credential),
      auto_select: false,
    });
    return id;
  }

  async renderButton(parent: HTMLElement, options: GoogleButtonOptions = {}) {
    const id = await this.load();
    id.renderButton(parent, { type: 'standard', theme: 'outline', size: 'large', ...options });
  }

  async prompt() {
    (await this.load()).prompt();
  }

  /** Stops Google from silently re-selecting the account after sign-out. */
  async disableAutoSelect() {
    try {
      (await this.load()).disableAutoSelect();
    } catch {
      // Google not reachable: nothing to disable.
    }
  }

  private loadScript(): Promise<GoogleAccountsId> {
    const view = this.document.defaultView as GoogleWindow | null;
    const existing = view?.google?.accounts?.id;
    if (existing) return Promise.resolve(existing);
    return new Promise((resolve, reject) => {
      const script = this.document.createElement('script');
      script.src = googleScriptUrl;
      script.async = true;
      script.defer = true;
      script.onload = () => {
        const id = (this.document.defaultView as GoogleWindow | null)?.google?.accounts?.id;
        if (id) resolve(id);
        else reject(new Error('Google Identity Services unavailable'));
      };
      script.onerror = () => {
        script.remove();
        reject(new Error('Google Identity Services failed to load'));
      };
      this.document.head.appendChild(script);
    });
  }
}
