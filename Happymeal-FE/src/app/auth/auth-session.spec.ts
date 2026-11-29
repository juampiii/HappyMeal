import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AuthSession, AuthTokens, sessionStorageKey } from './auth-session';

const tokens = (suffix: string): AuthTokens => ({
  accessToken: `access-${suffix}`,
  accessTokenExpiresAt: '2030-01-01T00:15:00Z',
  refreshToken: `refresh-${suffix}`,
  refreshTokenExpiresAt: '2030-04-01T00:00:00Z',
  member: { email: 'ana@example.com', displayName: 'Ana' },
});

function setup() {
  TestBed.configureTestingModule({
    providers: [provideHttpClient(), provideHttpClientTesting()],
  });
  return { auth: TestBed.inject(AuthSession), http: TestBed.inject(HttpTestingController) };
}

describe('AuthSession', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
  });

  it('exchanges the Google ID token and stores the session', async () => {
    const { auth, http } = setup();
    expect(auth.isSignedIn()).toBe(false);
    const result = auth.signInWithGoogle('google-id-token');
    const request = http.expectOne('/api/auth/google');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ idToken: 'google-id-token' });
    request.flush(tokens('1'));
    await result;
    expect(auth.isSignedIn()).toBe(true);
    expect(auth.member()).toEqual({ email: 'ana@example.com', displayName: 'Ana' });
    expect(auth.accessToken()).toBe('access-1');
    expect(JSON.parse(localStorage.getItem(sessionStorageKey)!).refreshToken).toBe('refresh-1');
  });

  it('keeps the signed-out state when the exchange is rejected', async () => {
    const { auth, http } = setup();
    const result = auth.signInWithGoogle('bad');
    http
      .expectOne('/api/auth/google')
      .flush({ code: 'auth.notMember' }, { status: 403, statusText: 'Forbidden' });
    await expect(result).rejects.toMatchObject({ status: 403 });
    expect(auth.isSignedIn()).toBe(false);
    expect(localStorage.getItem(sessionStorageKey)).toBeNull();
  });

  it('restores a stored session after reopening the app', () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
    const { auth } = setup();
    expect(auth.isSignedIn()).toBe(true);
    expect(auth.accessToken()).toBe('access-1');
  });

  it('ignores a corrupt stored session', () => {
    localStorage.setItem(sessionStorageKey, '{not json');
    expect(setup().auth.isSignedIn()).toBe(false);
    localStorage.setItem(sessionStorageKey, JSON.stringify({ accessToken: 1 }));
    TestBed.resetTestingModule();
    expect(setup().auth.isSignedIn()).toBe(false);
  });

  it('ignores a stored session with an invalid display name or expiry date', () => {
    const invalid = [
      { ...tokens('1'), member: { email: 'ana@example.com', displayName: 5 } },
      { ...tokens('1'), accessTokenExpiresAt: 'not a date' },
      { ...tokens('1'), refreshTokenExpiresAt: 'not a date' },
    ];
    for (const value of invalid) {
      localStorage.setItem(sessionStorageKey, JSON.stringify(value));
      TestBed.resetTestingModule();
      expect(setup().auth.isSignedIn()).toBe(false);
    }
  });

  it('replaces both stored tokens when refresh rotates them', async () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
    const { auth, http } = setup();
    const result = auth.refresh();
    const request = http.expectOne('/api/auth/refresh');
    expect(request.request.body).toEqual({ refreshToken: 'refresh-1' });
    request.flush(tokens('2'));
    await result;
    expect(auth.accessToken()).toBe('access-2');
    const stored = JSON.parse(localStorage.getItem(sessionStorageKey)!);
    expect(stored.accessToken).toBe('access-2');
    expect(stored.refreshToken).toBe('refresh-2');
  });

  it('shares one refresh request between concurrent callers', async () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
    const { auth, http } = setup();
    const first = auth.refresh();
    const second = auth.refresh();
    http.expectOne('/api/auth/refresh').flush(tokens('2'));
    await Promise.all([first, second]);
    http.verify();
  });

  it('ends the session on a rejected refresh token but keeps it on network errors', async () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
    const { auth, http } = setup();
    const offline = auth.refresh();
    http.expectOne('/api/auth/refresh').flush(null, { status: 503, statusText: 'Unavailable' });
    await expect(offline).rejects.toBeDefined();
    expect(auth.isSignedIn()).toBe(true);

    const rejected = auth.refresh();
    http
      .expectOne('/api/auth/refresh')
      .flush({ code: 'auth.invalidRefreshToken' }, { status: 401, statusText: 'Unauthorized' });
    await expect(rejected).rejects.toMatchObject({ status: 401 });
    expect(auth.isSignedIn()).toBe(false);
    expect(localStorage.getItem(sessionStorageKey)).toBeNull();
  });

  it('does not sign the user back in when a refresh finishes after sign-out', async () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
    const { auth, http } = setup();
    const refresh = auth.refresh();
    const refreshRequest = http.expectOne('/api/auth/refresh');
    const out = auth.signOut();
    http.expectOne('/api/auth/sign-out').flush(null, { status: 204, statusText: 'No Content' });
    await out;
    refreshRequest.flush(tokens('2'));
    await expect(refresh).rejects.toBeDefined();
    expect(auth.isSignedIn()).toBe(false);
    expect(localStorage.getItem(sessionStorageKey)).toBeNull();
  });

  it('keeps a newer session when the old refresh is rejected late', async () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
    const { auth, http } = setup();
    const refresh = auth.refresh();
    const refreshRequest = http.expectOne('/api/auth/refresh');
    const signIn = auth.signInWithGoogle('token');
    http.expectOne('/api/auth/google').flush(tokens('3'));
    await signIn;
    refreshRequest.flush(
      { code: 'auth.invalidRefreshToken' },
      { status: 401, statusText: 'Unauthorized' },
    );
    await expect(refresh).rejects.toMatchObject({ status: 401 });
    expect(auth.accessToken()).toBe('access-3');
    expect(JSON.parse(localStorage.getItem(sessionStorageKey)!).refreshToken).toBe('refresh-3');
  });

  it('rejects refresh without a session and sends nothing', async () => {
    const { auth, http } = setup();
    await expect(auth.refresh()).rejects.toBeDefined();
    http.verify();
  });

  it('revokes the refresh token and clears the session on sign-out', async () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
    const { auth, http } = setup();
    const result = auth.signOut();
    const request = http.expectOne('/api/auth/sign-out');
    expect(request.request.body).toEqual({ refreshToken: 'refresh-1' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await result;
    expect(auth.isSignedIn()).toBe(false);
    expect(localStorage.getItem(sessionStorageKey)).toBeNull();
  });

  it('clears the session on sign-out even when the call fails', async () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
    const { auth, http } = setup();
    const result = auth.signOut();
    http.expectOne('/api/auth/sign-out').error(new ProgressEvent('error'));
    await expect(result).resolves.toBeUndefined();
    expect(auth.isSignedIn()).toBe(false);
    expect(localStorage.getItem(sessionStorageKey)).toBeNull();
  });

  it('works for the page session when storage throws', async () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    const { auth, http } = setup();
    expect(auth.isSignedIn()).toBe(false);
    const result = auth.signInWithGoogle('token');
    http.expectOne('/api/auth/google').flush(tokens('1'));
    await result;
    expect(auth.isSignedIn()).toBe(true);
    const out = auth.signOut();
    http.expectOne('/api/auth/sign-out').flush(null, { status: 204, statusText: 'No Content' });
    await out;
    expect(auth.isSignedIn()).toBe(false);
  });

  describe('changes made in another tab', () => {
    const fromOtherTab = (key: string | null) =>
      window.dispatchEvent(new StorageEvent('storage', { key }));

    it('signs this tab out when the session is removed elsewhere', () => {
      localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
      const { auth } = setup();
      expect(auth.isSignedIn()).toBe(true);
      localStorage.removeItem(sessionStorageKey);
      fromOtherTab(sessionStorageKey);
      expect(auth.isSignedIn()).toBe(false);
      expect(auth.accessToken()).toBeNull();
    });

    it('signs this tab in or replaces the session stored elsewhere', () => {
      const { auth } = setup();
      localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('2')));
      fromOtherTab(sessionStorageKey);
      expect(auth.accessToken()).toBe('access-2');
      localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('3')));
      fromOtherTab(sessionStorageKey);
      expect(auth.accessToken()).toBe('access-3');
    });

    it('follows a cleared storage and ignores other keys', () => {
      localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
      const { auth } = setup();
      localStorage.removeItem(sessionStorageKey);
      fromOtherTab('happymeal.language');
      expect(auth.isSignedIn()).toBe(true);
      fromOtherTab(null);
      expect(auth.isSignedIn()).toBe(false);
    });

    it('stops listening when the service is destroyed', () => {
      localStorage.setItem(sessionStorageKey, JSON.stringify(tokens('1')));
      const { auth } = setup();
      TestBed.resetTestingModule();
      localStorage.removeItem(sessionStorageKey);
      fromOtherTab(sessionStorageKey);
      expect(auth.isSignedIn()).toBe(true);
    });
  });
});
