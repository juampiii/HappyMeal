import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { Router, provideRouter } from '@angular/router';
import { SignInPage } from './sign-in-page';
import { AuthSession } from './auth-session';
import { GoogleIdentity, GoogleNotConfiguredError } from './google-identity';

function setup(
  options: { signedIn?: boolean; googleFails?: boolean; notConfigured?: boolean } = {},
) {
  localStorage.clear();
  let credential: (idToken: string) => void = () => undefined;
  const google = {
    initialize: vi.fn((callback: (idToken: string) => void) => {
      credential = callback;
      return Promise.resolve({});
    }),
    renderButton: vi.fn().mockResolvedValue(undefined),
    disableAutoSelect: vi.fn(),
  };
  if (options.googleFails) google.initialize.mockRejectedValueOnce(new Error('offline'));
  if (options.notConfigured) {
    google.initialize.mockRejectedValueOnce(new GoogleNotConfiguredError());
  }
  const auth = {
    isSignedIn: vi.fn().mockReturnValue(options.signedIn ?? false),
    signInWithGoogle: vi.fn(),
  };
  TestBed.configureTestingModule({
    imports: [SignInPage],
    providers: [
      provideRouter([]),
      { provide: GoogleIdentity, useValue: google },
      { provide: AuthSession, useValue: auth },
    ],
  });
  const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  const fixture = TestBed.createComponent(SignInPage);
  fixture.detectChanges();
  const text = () => fixture.nativeElement.textContent as string;
  return {
    fixture,
    google,
    auth,
    navigate,
    text,
    signInWith: (token: string) => credential(token),
  };
}

const apiError = (status: number, code?: string) =>
  new HttpErrorResponse({ status, error: code ? { code } : null });

describe('SignInPage', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
  });

  it('explains the sign-in and shows the Google button once it is ready', async () => {
    const { fixture, google, text } = setup();
    expect(text()).toContain('Entra en nuestro recetario');
    expect(text()).toContain('Preparando el acceso con Google');
    await vi.waitFor(() => expect(google.renderButton).toHaveBeenCalled());
    fixture.detectChanges();
    expect(text()).not.toContain('Preparando el acceso con Google');
    expect(fixture.nativeElement.querySelector('.google-button').hidden).toBe(false);
    expect(document.activeElement).toBe(fixture.nativeElement.querySelector('h1'));
  });

  it('signs in with the Google credential and goes to the recipe book', async () => {
    const { google, auth, navigate, signInWith } = setup();
    auth.signInWithGoogle.mockResolvedValue({});
    await vi.waitFor(() => expect(google.renderButton).toHaveBeenCalled());
    signInWith('google-token');
    await vi.waitFor(() => expect(navigate).toHaveBeenCalledWith('/'));
    expect(auth.signInWithGoogle).toHaveBeenCalledWith('google-token');
  });

  it('shows a localized alert when Google rejects the token', async () => {
    const { fixture, google, auth, navigate, text, signInWith } = setup();
    auth.signInWithGoogle.mockRejectedValue(apiError(401, 'auth.invalidGoogleToken'));
    await vi.waitFor(() => expect(google.renderButton).toHaveBeenCalled());
    signInWith('bad');
    await vi.waitFor(() => expect(auth.signInWithGoogle).toHaveBeenCalled());
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[role="alert"]')).not.toBeNull();
    });
    expect(text()).toContain('No hemos podido verificar tu cuenta de Google');
    expect(navigate).not.toHaveBeenCalled();
    fixture.componentInstance.i18n.setLanguage('en');
    fixture.detectChanges();
    expect(text()).toContain('We could not verify your Google account');
  });

  it('goes to the no-access page when the account is not a member', async () => {
    const { google, auth, navigate, signInWith } = setup();
    auth.signInWithGoogle.mockRejectedValue(apiError(403, 'auth.notMember'));
    await vi.waitFor(() => expect(google.renderButton).toHaveBeenCalled());
    signInWith('token');
    await vi.waitFor(() => expect(navigate).toHaveBeenCalledWith('/no-access'));
    expect(navigate).not.toHaveBeenCalledWith('/');
  });

  it('shows a generic localized error for any other failure', async () => {
    const { fixture, google, auth, text, signInWith } = setup();
    auth.signInWithGoogle.mockRejectedValue(apiError(500, 'error.unexpected'));
    await vi.waitFor(() => expect(google.renderButton).toHaveBeenCalled());
    signInWith('token');
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[role="alert"]')).not.toBeNull();
    });
    expect(text()).toContain('No se ha podido completar la acción');
    expect(text()).not.toContain('error.unexpected');
  });

  it('ignores a second credential while signing in', async () => {
    const { google, auth, navigate, signInWith } = setup();
    let finish!: (value: unknown) => void;
    auth.signInWithGoogle.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    await vi.waitFor(() => expect(google.renderButton).toHaveBeenCalled());
    signInWith('first');
    signInWith('second');
    expect(auth.signInWithGoogle).toHaveBeenCalledTimes(1);
    finish({});
    await vi.waitFor(() => expect(navigate).toHaveBeenCalledWith('/'));
    expect(auth.signInWithGoogle).toHaveBeenCalledTimes(1);
  });

  it('shows a not-configured alert without retry when the client id is missing', async () => {
    const { fixture, google, text } = setup({ notConfigured: true });
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[role="alert"]')).not.toBeNull();
    });
    expect(text()).toContain('El acceso con Google no está configurado');
    expect(text()).not.toContain('No se ha podido cargar');
    expect(fixture.nativeElement.querySelector('[role="alert"] button')).toBeNull();
    expect(google.renderButton).not.toHaveBeenCalled();
    fixture.componentInstance.i18n.setLanguage('en');
    fixture.detectChanges();
    expect(text()).toContain('Google sign-in is not configured');
  });

  it('shows an alert with a retry when Google cannot be loaded', async () => {
    const { fixture, google, text } = setup({ googleFails: true });
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[role="alert"]')).not.toBeNull();
    });
    expect(text()).toContain('No se ha podido cargar el acceso con Google');
    const retry: HTMLButtonElement = fixture.nativeElement.querySelector('[role="alert"] button');
    expect(retry.textContent).toContain('Reintentar');
    google.renderButton.mockClear();
    retry.click();
    await vi.waitFor(() => expect(google.renderButton).toHaveBeenCalled());
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[role="alert"]')).toBeNull();
    });
    expect(document.activeElement).toBe(fixture.nativeElement.querySelector('h1'));
  });

  it('redirects to the recipe book when already signed in', () => {
    const { google, navigate } = setup({ signedIn: true });
    expect(navigate).toHaveBeenCalledWith('/');
    expect(google.initialize).not.toHaveBeenCalled();
  });
});
