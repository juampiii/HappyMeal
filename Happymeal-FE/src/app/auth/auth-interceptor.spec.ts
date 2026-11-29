import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { authInterceptor } from './auth-interceptor';
import { AuthSession, AuthTokens, sessionStorageKey } from './auth-session';

const tokens = (suffix: string, expiresAt = '2030-01-01T00:15:00Z'): AuthTokens => ({
  accessToken: `access-${suffix}`,
  accessTokenExpiresAt: expiresAt,
  refreshToken: `refresh-${suffix}`,
  refreshTokenExpiresAt: '2030-04-01T00:00:00Z',
  member: { email: 'ana@example.com', displayName: 'Ana' },
});

function setup(session: AuthTokens | null) {
  localStorage.clear();
  if (session) localStorage.setItem(sessionStorageKey, JSON.stringify(session));
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([authInterceptor])),
      provideHttpClientTesting(),
      provideRouter([]),
    ],
  });
  const router = TestBed.inject(Router);
  const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
  return {
    client: TestBed.inject(HttpClient),
    http: TestBed.inject(HttpTestingController),
    auth: TestBed.inject(AuthSession),
    navigate,
  };
}

/** The interceptor sends calls asynchronously, so wait for the request to appear. */
const next = (http: HttpTestingController, url: string) => vi.waitFor(() => http.expectOne(url));

const soon = () => new Date(Date.now() + 10_000).toISOString();
const unauthorized = { status: 401, statusText: 'Unauthorized' };

describe('authInterceptor', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
  });

  it('attaches the bearer token to protected calls', async () => {
    const { client, http } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/api/recipes'));
    const request = await next(http, '/api/recipes');
    expect(request.request.headers.get('Authorization')).toBe('Bearer access-1');
    request.flush([]);
    await result;
    http.verify();
  });

  it('does not attach the token to auth endpoints', async () => {
    const { client, http } = setup(tokens('1'));
    const result = firstValueFrom(client.post('/api/auth/google', {}));
    const request = await next(http, '/api/auth/google');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
    await result;
  });

  it('does not attach the token to calls outside the API', async () => {
    const { client, http } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/assets/data.json'));
    const request = await next(http, '/assets/data.json');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
    await result;
  });

  it('renews once before the token expires and then makes the call', async () => {
    const { client, http, auth } = setup(tokens('1', soon()));
    const result = firstValueFrom(client.get('/api/recipes'));
    const refresh = await next(http, '/api/auth/refresh');
    expect(refresh.request.body).toEqual({ refreshToken: 'refresh-1' });
    refresh.flush(tokens('2'));
    const request = await next(http, '/api/recipes');
    expect(request.request.headers.get('Authorization')).toBe('Bearer access-2');
    request.flush([]);
    await result;
    expect(auth.accessToken()).toBe('access-2');
    http.verify();
  });

  it('ends the session and goes to sign-in when the renewal is rejected', async () => {
    const { client, http, auth, navigate } = setup(tokens('1', soon()));
    const result = firstValueFrom(client.get('/api/recipes'));
    const refresh = await next(http, '/api/auth/refresh');
    refresh.flush({ code: 'auth.invalidRefreshToken' }, unauthorized);
    await expect(result).rejects.toMatchObject({ status: 401 });
    expect(auth.isSignedIn()).toBe(false);
    expect(navigate).toHaveBeenCalledWith('/sign-in');
    http.verify();
  });

  it('refreshes once after a 401 and retries the call once', async () => {
    const { client, http, navigate } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/api/recipes'));
    (await next(http, '/api/recipes')).flush({ code: 'auth.unauthenticated' }, unauthorized);
    const refresh = await next(http, '/api/auth/refresh');
    refresh.flush(tokens('2'));
    const retry = await next(http, '/api/recipes');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer access-2');
    retry.flush([]);
    await result;
    expect(navigate).not.toHaveBeenCalled();
    http.verify();
  });

  it('does not retry twice when the retried call is still unauthorized', async () => {
    const { client, http } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/api/recipes'));
    (await next(http, '/api/recipes')).flush({}, unauthorized);
    const refresh = await next(http, '/api/auth/refresh');
    refresh.flush(tokens('2'));
    const retry = await next(http, '/api/recipes');
    retry.flush({}, unauthorized);
    await expect(result).rejects.toMatchObject({ status: 401 });
    http.verify();
  });

  it('goes to sign-in when the refresh after a 401 ends the session', async () => {
    const { client, http, auth, navigate } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/api/recipes'));
    (await next(http, '/api/recipes')).flush({}, unauthorized);
    const refresh = await next(http, '/api/auth/refresh');
    refresh.flush({ code: 'auth.invalidRefreshToken' }, unauthorized);
    await expect(result).rejects.toMatchObject({ status: 401 });
    expect(auth.isSignedIn()).toBe(false);
    expect(navigate).toHaveBeenCalledWith('/sign-in');
    http.verify();
  });

  it('keeps the session and the original error when the refresh fails offline', async () => {
    const { client, http, auth, navigate } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/api/recipes'));
    (await next(http, '/api/recipes')).flush({}, unauthorized);
    const refresh = await next(http, '/api/auth/refresh');
    refresh.flush({}, { status: 503, statusText: 'Unavailable' });
    await expect(result).rejects.toMatchObject({ status: 401 });
    expect(auth.isSignedIn()).toBe(true);
    expect(navigate).not.toHaveBeenCalled();
    http.verify();
  });

  it('goes to no-access on a non-member 403 without retrying', async () => {
    const { client, http, navigate, auth } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/api/recipes'));
    (await next(http, '/api/recipes')).flush(
      { code: 'auth.notMember' },
      { status: 403, statusText: 'Forbidden' },
    );
    await expect(result).rejects.toMatchObject({ status: 403 });
    expect(navigate).toHaveBeenCalledWith('/no-access');
    expect(auth.isSignedIn()).toBe(false);
    http.verify();
  });

  it('ignores other 403 answers', async () => {
    const { client, http, navigate, auth } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/api/recipes'));
    (await next(http, '/api/recipes')).flush(
      { code: 'other' },
      { status: 403, statusText: 'Forbidden' },
    );
    await expect(result).rejects.toMatchObject({ status: 403 });
    expect(navigate).not.toHaveBeenCalled();
    expect(auth.isSignedIn()).toBe(true);
  });

  it('goes to sign-in when an unsigned call is rejected', async () => {
    const { client, http, navigate } = setup(null);
    const result = firstValueFrom(client.get('/api/recipes'));
    const request = await next(http, '/api/recipes');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({}, unauthorized);
    await expect(result).rejects.toMatchObject({ status: 401 });
    expect(navigate).toHaveBeenCalledWith('/sign-in');
    http.verify();
  });

  it('retries directly with the newer token when another call already renewed the session', async () => {
    const { client, http, auth, navigate } = setup(tokens('1'));
    const result = firstValueFrom(client.get('/api/recipes'));
    const first = await next(http, '/api/recipes');
    expect(first.request.headers.get('Authorization')).toBe('Bearer access-1');
    const renewed = auth.signInWithGoogle('google-token');
    http.expectOne('/api/auth/google').flush(tokens('2'));
    await renewed;
    first.flush({}, unauthorized);
    const retry = await next(http, '/api/recipes');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer access-2');
    retry.flush([]);
    await result;
    http.expectNone('/api/auth/refresh');
    expect(navigate).not.toHaveBeenCalled();
  });

  it('still fails with the original error when navigation itself fails', async () => {
    const { client, http, navigate } = setup(null);
    navigate.mockRejectedValue(new Error('navigation failed'));
    const result = firstValueFrom(client.get('/api/recipes'));
    (await next(http, '/api/recipes')).flush({}, unauthorized);
    await expect(result).rejects.toMatchObject({ status: 401 });
    expect(navigate).toHaveBeenCalledWith('/sign-in');
  });
});
