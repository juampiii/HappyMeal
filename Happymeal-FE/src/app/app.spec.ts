import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { App } from './app';
import { sessionStorageKey } from './auth/auth-session';
import { GoogleIdentity } from './auth/google-identity';
import { languageStorageKey } from './i18n/i18n';

const providers = [
  provideRouter([]),
  provideHttpClient(),
  provideHttpClientTesting(),
  { provide: GoogleIdentity, useValue: { disableAutoSelect: vi.fn() } },
];
const session = {
  accessToken: 'access',
  accessTokenExpiresAt: '2099-01-01T00:15:00Z',
  refreshToken: 'refresh',
  refreshTokenExpiresAt: '2099-04-01T00:00:00Z',
  member: { email: 'ana@example.com', displayName: 'Ana' },
};
describe('App', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());
  it('shows the Spanish recipe-book identity', async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers,
    }).compileComponents();
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Nuestro recetario');
  });
  it('switches language using the accessible selector without navigating', async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers,
    }).compileComponents();
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const selector: HTMLSelectElement =
      fixture.nativeElement.querySelector('.language-picker select');
    selector.value = 'en';
    selector.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Our recipe book');
    expect(fixture.nativeElement.textContent).toContain('Language');
    expect(document.documentElement.lang).toBe('en');
    expect(localStorage.getItem(languageStorageKey)).toBe('en');
  });
  it('hides the sign-out control when nobody is signed in', async () => {
    await TestBed.configureTestingModule({ imports: [App], providers }).compileComponents();
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.sign-out')).toBeNull();
  });
  it('shows a sign-out control when signed in that ends the session and goes to sign-in', async () => {
    localStorage.setItem(sessionStorageKey, JSON.stringify(session));
    await TestBed.configureTestingModule({ imports: [App], providers }).compileComponents();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const button: HTMLButtonElement = fixture.nativeElement.querySelector('.sign-out');
    expect(button.textContent).toContain('Cerrar sesión');
    button.click();
    await vi.waitFor(() => expect(navigate).toHaveBeenCalledWith('/sign-in'));
    const request = TestBed.inject(HttpTestingController).expectOne('/api/auth/sign-out');
    expect(request.request.body).toEqual({ refreshToken: 'refresh' });
    expect(localStorage.getItem(sessionStorageKey)).toBeNull();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.sign-out')).toBeNull();
  });
});
