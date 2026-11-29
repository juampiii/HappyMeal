import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { NoAccessPage } from './no-access-page';
import { AuthSession } from './auth-session';
import { GoogleIdentity } from './google-identity';

function setup() {
  localStorage.clear();
  const auth = { signOut: vi.fn().mockResolvedValue(undefined) };
  const google = { disableAutoSelect: vi.fn() };
  TestBed.configureTestingModule({
    imports: [NoAccessPage],
    providers: [
      provideRouter([]),
      { provide: AuthSession, useValue: auth },
      { provide: GoogleIdentity, useValue: google },
    ],
  });
  const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  const fixture = TestBed.createComponent(NoAccessPage);
  fixture.detectChanges();
  return { fixture, auth, google, navigate };
}

describe('NoAccessPage', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
  });

  it('explains the missing access in the active language and moves focus to the heading', () => {
    const { fixture } = setup();
    const element: HTMLElement = fixture.nativeElement;
    expect(element.querySelector('h1')?.textContent).toContain('No tienes acceso');
    expect(document.activeElement).toBe(element.querySelector('h1'));
    fixture.componentInstance.i18n.setLanguage('en');
    fixture.detectChanges();
    expect(element.querySelector('h1')?.textContent).toContain('You do not have access');
    expect(element.querySelector('button')?.textContent).toContain('Use another Google account');
  });

  it('signs out locally and goes to sign-in from "use another account"', async () => {
    const { fixture, auth, google, navigate } = setup();
    const button: HTMLButtonElement = fixture.nativeElement.querySelector('button');
    expect(button.textContent).toContain('Usar otra cuenta de Google');
    button.click();
    await vi.waitFor(() => expect(navigate).toHaveBeenCalledWith('/sign-in'));
    expect(auth.signOut).toHaveBeenCalledTimes(1);
    expect(google.disableAutoSelect).toHaveBeenCalledTimes(1);
  });
});
