import { DOCUMENT, DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

export interface Member {
  email: string;
  displayName: string | null;
}
/** Body returned by POST /api/auth/google and POST /api/auth/refresh. */
export interface AuthTokens {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  member: Member;
}

export const sessionStorageKey = 'happymeal.session';

@Injectable({ providedIn: 'root' })
export class AuthSession {
  private http = inject(HttpClient);
  private document = inject(DOCUMENT);
  private destroyRef = inject(DestroyRef);
  private state = signal<AuthTokens | null>(this.read());
  private refreshing: Promise<AuthTokens> | null = null;
  private refreshingFor: string | null = null;

  constructor() {
    this.listenToOtherTabs();
  }

  readonly session = this.state.asReadonly();
  readonly member = computed(() => this.state()?.member ?? null);
  readonly isSignedIn = computed(() => this.state() !== null);

  accessToken(): string | null {
    return this.state()?.accessToken ?? null;
  }

  accessTokenExpiresAt(): Date | null {
    const value = this.state()?.accessTokenExpiresAt;
    return value ? new Date(value) : null;
  }

  /** Exchanges a Google ID token for the API session. Failures keep the current state. */
  async signInWithGoogle(idToken: string): Promise<AuthTokens> {
    const tokens = await firstValueFrom(
      this.http.post<AuthTokens>('/api/auth/google', { idToken }),
    );
    this.store(tokens);
    return tokens;
  }

  /**
   * Rotates the refresh token. Concurrent callers share one request, because a used
   * refresh token is invalidated by the API. A 401/403 answer ends the session; other
   * failures (offline, 5xx) keep it so a later attempt can succeed.
   */
  refresh(): Promise<AuthTokens> {
    const refreshToken = this.state()?.refreshToken;
    if (!refreshToken) return Promise.reject(new Error('No refresh token'));
    if (!this.refreshing || this.refreshingFor !== refreshToken) {
      this.refreshingFor = refreshToken;
      this.refreshing = this.rotate(refreshToken);
    }
    return this.refreshing;
  }

  /** Applies the outcome only while the session that sent `sent` is still the current one. */
  private async rotate(sent: string): Promise<AuthTokens> {
    try {
      const tokens = await firstValueFrom(
        this.http.post<AuthTokens>('/api/auth/refresh', { refreshToken: sent }),
      );
      if (this.state()?.refreshToken !== sent) {
        throw new Error('The session changed while refreshing');
      }
      this.store(tokens);
      return tokens;
    } catch (error: unknown) {
      const status = (error as { status?: number })?.status;
      if ((status === 401 || status === 403) && this.state()?.refreshToken === sent) {
        this.clear();
      }
      throw error;
    } finally {
      if (this.refreshingFor === sent) {
        this.refreshing = null;
        this.refreshingFor = null;
      }
    }
  }

  /** Revokes the refresh token and always clears the local session, even if the call fails. */
  async signOut(): Promise<void> {
    const refreshToken = this.state()?.refreshToken;
    this.clear();
    if (!refreshToken) return;
    try {
      await firstValueFrom(this.http.post<void>('/api/auth/sign-out', { refreshToken }));
    } catch {
      // The local session is already gone; the server token expires on its own.
    }
  }

  /** Drops the local session without calling the API (for example after a rejected refresh). */
  clear() {
    this.state.set(null);
    try {
      this.storage()?.removeItem(sessionStorageKey);
    } catch {
      // Blocked storage must not prevent leaving the session.
    }
  }

  private store(tokens: AuthTokens) {
    this.state.set(tokens);
    try {
      this.storage()?.setItem(sessionStorageKey, JSON.stringify(tokens));
    } catch {
      // Blocked or full storage: the session lasts until the page is closed.
    }
  }

  private read(): AuthTokens | null {
    try {
      const raw = this.storage()?.getItem(sessionStorageKey);
      if (!raw) return null;
      const value = JSON.parse(raw) as Partial<AuthTokens> | null;
      const valid =
        typeof value?.accessToken === 'string' &&
        typeof value.accessTokenExpiresAt === 'string' &&
        typeof value.refreshToken === 'string' &&
        typeof value.refreshTokenExpiresAt === 'string' &&
        typeof value.member?.email === 'string' &&
        (value.member.displayName === null || typeof value.member.displayName === 'string') &&
        !Number.isNaN(Date.parse(value.accessTokenExpiresAt)) &&
        !Number.isNaN(Date.parse(value.refreshTokenExpiresAt));
      return valid ? (value as AuthTokens) : null;
    } catch {
      return null;
    }
  }

  /** Follows sign-in and sign-out done in another tab of the same browser. */
  private listenToOtherTabs() {
    const view = this.document.defaultView;
    if (!view || typeof view.addEventListener !== 'function') return;
    const onStorage = (event: StorageEvent) => {
      // A null key means the whole storage was cleared.
      if (event.key !== null && event.key !== sessionStorageKey) return;
      this.state.set(this.read());
    };
    view.addEventListener('storage', onStorage);
    this.destroyRef.onDestroy(() => view.removeEventListener('storage', onStorage));
  }

  private storage(): Storage | undefined {
    try {
      return this.document.defaultView?.localStorage;
    } catch {
      return undefined;
    }
  }
}
