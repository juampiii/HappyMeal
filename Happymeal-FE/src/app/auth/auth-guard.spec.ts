import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import {
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  provideRouter,
} from '@angular/router';
import { authGuard } from './auth-guard';
import { sessionStorageKey } from './auth-session';

function run() {
  return TestBed.runInInjectionContext(() =>
    authGuard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
  );
}

describe('authGuard', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });
  afterEach(() => localStorage.clear());

  it('redirects an unsigned visitor to the sign-in page', () => {
    const result = run();
    expect(TestBed.inject(Router).serializeUrl(result as never)).toBe('/sign-in');
  });

  it('lets a signed-in member through', () => {
    localStorage.setItem(
      sessionStorageKey,
      JSON.stringify({
        accessToken: 'access',
        accessTokenExpiresAt: '2030-01-01T00:15:00Z',
        refreshToken: 'refresh',
        refreshTokenExpiresAt: '2030-04-01T00:00:00Z',
        member: { email: 'ana@example.com', displayName: 'Ana' },
      }),
    );
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    expect(run()).toBe(true);
  });
});
